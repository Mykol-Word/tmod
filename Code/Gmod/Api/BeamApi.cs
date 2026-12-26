using System;
using Vector = System.Numerics.Vector3;

// a beam from one place to another, or around one, that ends by itself
public sealed class TimedBeam
{
	public LuaMaterial Material { get; init; }
	public Paint Colour { get; init; }
	public double Start { get; init; }
	public float Seconds { get; init; }
	public float Width { get; init; }
	public float EndWidth { get; init; }

	// how far it jumps to the sides
	public float Amplitude { get; init; }

	// what it goes between, or the middle of a ring that grows from one radius to another
	public Func<Vector> From { get; init; }
	public Func<Vector> To { get; init; }
	public (float From, float To)? Radius { get; init; }
}

// draws beams, glowing sprites and trails, which are the server's or an effect
public sealed class BeamApi
{
	private const int MAX_BEAMS = 512;
	private const int RING_PARTS = 32;
	private const int JAGGED_PARTS = 16;
	private const int MAX_TRAIL = 128;
	private const int FULL = 255;
	private const int POINTS = 0;
	private const int ENDS = 2;
	private const int HOSE = 3;
	private const int GLOW = 3;
	private const int WORLD_GLOW = 9;
	private const int NEVER_FADES = 14;

	// more than half as wide as any image is
	private const float LARGEST_SPRITE = 1024;
	private const float MIN_SECONDS = 0.1f;
	private const float GLOW_DISTANCE = 200;

	// how far away what glows starts to fade
	private const float GLOW_REACH = 1200;
	private const float USUAL_GLOW_SIZE = 2;

	// how bright of 255 a glow is that nobody notices
	private const float FAINTEST_GLOW = 3;
	private const float TEXTURE_LENGTH = 128;
	private const float JOLTS_A_SECOND = 20;
	private const float TRAIL_STEP = 0.03f;
	private const float SPRITE_SECONDS = 0.1f;
	private const float SHORTEST_TRAIL = 0.5f;

	// where something with a trail was lately
	private sealed class Trail
	{
		public List<(Vector Position, double Time)> Points { get; } = new();
		public int LastFrame { get; set; }

		// how it looks, read again only when the server changes it
		public int Version { get; set; } = -1;
		public float Seconds { get; set; }
		public float Wide { get; set; }
		public float Narrow { get; set; }
		public float Repeats { get; set; }
		public byte Brightness { get; set; }
		public LuaMaterial Material { get; set; }

		// what it is on
		public int Target { get; set; }
		public int Attachment { get; set; }
	}

	// how an image that faces the player looks, read again only when the server or lua changes it
	private sealed class Sprite
	{
		public int Version { get; set; } = -1;
		public LuaMaterial Material { get; set; }
		public float Size { get; set; }
		public int Mode { get; set; }
		public bool Fades { get; set; }
		public Paint Colour { get; set; }
		public float GlowSize { get; set; }
		public LuaVisibility Visibility { get; } = new();

		// what it is on
		public int Target { get; set; }
		public int Attachment { get; set; }
	}

	private readonly ClientLua lua;
	private readonly List<TimedBeam> beams = new();
	private readonly List<(LuaMaterial Material, Vector Position, float Size, Paint Colour, double End)> sprites = new();
	private readonly Dictionary<LuaEntity, Trail> trails = new();
	private readonly Dictionary<LuaEntity, Sprite> glows = new();
	private readonly List<StageCorner> corners = new();

	public BeamApi( ClientLua lua )
	{
		this.lua = lua;
		lua.Api.Add( "effects.BeamRingPoint", call =>
		{
			var middle = call.Vector( 1 );
			var extra = call[8].Table;
			Add( new TimedBeam
			{
				Material = lua.Materials.Find( extra?["material"].String?.Text ?? "sprites/laserbeam" ),
				Colour = SurfaceApi.ReadColour( call.Table( 7 ) ),
				Start = lua.Time,
				Seconds = (float)call.Number( 2 ),
				Width = (float)call.Number( 5 ),
				EndWidth = (float)call.Number( 5 ),
				Amplitude = (float)call.Number( 6 ),
				From = () => middle,
				Radius = ((float)call.Number( 3 ), (float)call.Number( 4 ))
			} );
			return call.Return();
		} );
	}

	// shows an event of the server if it is a beam or a sprite
	public bool Show( Entity action )
	{
		switch ( action.Class.Name )
		{
			case "CTEBeamPoints":
				ShowBeam( action, At( action.GetVector( "m_vecStartPoint" ) ), At( action.GetVector( "m_vecEndPoint" ) ) );
				return true;

			case "CTEBeamEntPoint":
				ShowBeam( action, On( action.GetInt( "m_nStartEntity" ), action.GetVector( "m_vecStartPoint" ) ), On( action.GetInt( "m_nEndEntity" ), action.GetVector( "m_vecEndPoint" ) ) );
				return true;

			case "CTEBeamEnts" or "CTEBeamLaser":
				ShowBeam( action, On( action.GetInt( "m_nStartEntity" ), Vector.Zero ), On( action.GetInt( "m_nEndEntity" ), Vector.Zero ) );
				return true;

			case "CTEBeamRingPoint":
				ShowBeam( action, At( action.GetVector( "m_vecCenter" ) ), null, (action.GetFloat( "m_flStartRadius" ), action.GetFloat( "m_flEndRadius" )) );
				return true;

			case "CTEBeamRing":
				ShowRing( action, On( action.GetInt( "m_nStartEntity" ), Vector.Zero ), On( action.GetInt( "m_nEndEntity" ), Vector.Zero ) );
				return true;

			case "CTEGlowSprite":
				ShowSprite( action, action.GetFloat( "m_fLife" ) );
				return true;

			case "CTESprite":
				ShowSprite( action, SPRITE_SECONDS );
				return true;

			default:
				return false;
		}
	}

	// draws what is left of beams and sprites that end by themselves
	public void Draw()
	{
		beams.RemoveAll( beam => lua.Time > beam.Start + beam.Seconds );
		sprites.RemoveAll( sprite => lua.Time > sprite.End );

		foreach ( var beam in beams )
		{
			Draw( beam );
		}

		foreach ( var (material, position, size, colour, _) in sprites )
		{
			lua.Stage.DrawSprite( material, position, material.Texture.Width * size, material.Texture.Height * size, colour );
		}

		foreach ( var entity in glows.Keys.Where( entity => !entity.IsValid ).ToList() )
		{
			glows.Remove( entity );
		}

		foreach ( var (entity, _) in trails.Where( pair => pair.Value.LastFrame < lua.FrameNumber - 1 ).ToList() )
		{
			trails.Remove( entity );
		}
	}

	// draws a beam that is an entity
	public void DrawBeam( LuaEntity entity )
	{
		var source = entity.Source;
		var type = source.GetInt( "m_nBeamType" );
		var last = Math.Clamp( source.GetInt( "m_nNumBeamEnts" ) - 1, 0, 9 );
		var from = type == ENDS && FindEnd( source, 0 ) is { } start ? start : lua.GetPlace( entity ).Position;
		var to = type is not (POINTS or HOSE) && FindEnd( source, last ) is { } end ? end : source.GetVector( "m_vecEndPos" );
		var colour = Paint.Unpack( EntityApi.GetColour( entity ) );
		DrawLine( FindMaterial( source ), from, to, source.GetFloat( "m_fWidth" ), source.GetFloat( "m_fEndWidth" ), source.GetFloat( "m_fAmplitude" ), colour );
	}

	// draws an image that always faces the player
	public void DrawSprite( LuaEntity entity )
	{
		if ( !glows.TryGetValue( entity, out var sprite ) )
			glows[entity] = sprite = new Sprite();

		if ( sprite.Version != entity.Source.Version || entity.IsChanged )
			Read( sprite, entity );

		var position = lua.GetEntityPlace( sprite.Target, sprite.Attachment )?.Position ?? lua.GetPlace( entity ).Position;
		var distance = Vector.Distance( position, lua.Stage.Camera.Position );

		// one that glows looks as large from everywhere
		var size = sprite.Mode == GLOW ? sprite.Size * distance / GLOW_DISTANCE : sprite.Size;
		var colour = sprite.Colour;

		if ( sprite.Mode is GLOW or WORLD_GLOW )
		{
			var share = sprite.Fades ? MathF.Min( 1, GLOW_REACH * GLOW_REACH / (distance * distance) ) : 1;

			if ( colour.Alpha * share < FAINTEST_GLOW || !lua.Stage.IsInView( position, size * LARGEST_SPRITE ) )
				return;

			colour = colour with { Alpha = (byte)(colour.Alpha * share * lua.Lights.Look( sprite.Visibility, position, sprite.GlowSize )) };
		}

		if ( sprite.Material is not { Texture: { } texture } material )
			return;

		if ( material.IsSprite )
			material.Values[LuaMaterial.SPRITE_MODE] = sprite.Mode;

		lua.Stage.DrawSprite( material, position, texture.Width * size, texture.Height * size, colour );
	}

	private void Read( Sprite sprite, LuaEntity entity )
	{
		var source = entity.Source;
		sprite.Version = source.Version;
		sprite.Material = FindMaterial( source );
		sprite.Size = source.GetFloat( "m_flSpriteScale" ) is > 0 and var scale ? scale : 1;
		sprite.Mode = source.GetInt( "m_nRenderMode" );
		sprite.Fades = source.GetInt( "m_nRenderFX" ) != NEVER_FADES;
		sprite.Colour = Paint.Unpack( EntityApi.GetColour( entity ) ) with { Alpha = (byte)Math.Clamp( source.GetInt( "m_nBrightness" ), 0, FULL ) };
		sprite.GlowSize = source.GetFloat( "m_flGlowProxySize" ) is > 0 and var proxy ? proxy : USUAL_GLOW_SIZE;
		sprite.Target = source.GetInt( "m_hAttachedToEntity" );
		sprite.Attachment = source.GetInt( "m_nAttachment" );
	}

	// draws the band something leaves behind where it moves
	public void DrawTrail( LuaEntity entity )
	{
		if ( !trails.TryGetValue( entity, out var trail ) )
			trails[entity] = trail = new Trail();

		if ( trail.Version != entity.Source.Version )
			Read( trail, entity.Source );

		var place = lua.GetEntityPlace( trail.Target, trail.Attachment )?.Position ?? lua.GetPlace( entity ).Position;
		var points = trail.Points;
		var ended = 0;
		trail.LastFrame = lua.FrameNumber;

		while ( ended < points.Count && lua.Time > points[ended].Time + trail.Seconds )
		{
			ended++;
		}

		points.RemoveRange( 0, ended );

		if ( points.Count == 0 || lua.Time > points[^1].Time + MathF.Max( TRAIL_STEP, trail.Seconds / MAX_TRAIL ) )
			points.Add( (place, lua.Time) );

		var colour = Paint.Unpack( EntityApi.GetColour( entity ) ) with { Alpha = trail.Brightness };
		var (low, high) = (place, place);

		foreach ( var (position, _) in points )
		{
			(low, high) = (Vector.Min( low, position ), Vector.Max( high, position ));
		}

		var reach = Vector.Distance( low, high ) / 2;

		// something at rest leaves nothing behind it
		if ( colour.Alpha == 0 || reach < SHORTEST_TRAIL || !lua.Stage.IsInView( (low + high) / 2, reach + MathF.Max( trail.Wide, trail.Narrow ) ) )
			return;

		corners.Clear();
		var length = 0f;

		for ( var i = 0; i <= points.Count; i++ )
		{
			var (position, time) = i < points.Count ? points[i] : (place, lua.Time);
			var age = trail.Seconds <= 0 ? 0 : (float)((lua.Time - time) / trail.Seconds);
			length += corners.Count == 0 ? 0 : Vector.Distance( corners[^1].Position, position );
			corners.Add( new StageCorner( position, trail.Wide + (trail.Narrow - trail.Wide) * age, length * trail.Repeats, colour with { Alpha = (byte)(colour.Alpha * Math.Clamp( 1 - age, 0, 1 )) } ) );
		}

		lua.Stage.DrawBeam( trail.Material, corners );
	}

	private void Read( Trail trail, Entity source )
	{
		trail.Version = source.Version;
		trail.Seconds = source.GetFloat( "m_flLifeTime" );
		trail.Wide = source.GetFloat( "m_flStartWidth" );
		trail.Narrow = source.GetFloat( "m_flEndWidth" );
		trail.Repeats = source.GetFloat( "m_flTextureRes" );
		trail.Brightness = (byte)Math.Clamp( source.GetInt( "m_nBrightness" ), 0, FULL );
		trail.Target = source.GetInt( "m_hAttachedToEntity" );
		trail.Attachment = source.GetInt( "m_nAttachment" );
		trail.Material = FindMaterial( source );
	}

	private void Add( TimedBeam beam )
	{
		if ( beams.Count < MAX_BEAMS )
			beams.Add( beam );
	}

	private void ShowRing( Entity action, Func<Vector> from, Func<Vector> to )
	{
		var radius = Vector.Distance( from(), to() ) / 2;
		ShowBeam( action, () => (from() + to()) / 2, null, (radius, radius) );
	}

	private void ShowBeam( Entity action, Func<Vector> from, Func<Vector> to, (float From, float To)? radius = null )
	{
		Add( new TimedBeam
		{
			Material = FindMaterial( action ),
			Colour = new Paint( (byte)action.GetInt( "r" ), (byte)action.GetInt( "g" ), (byte)action.GetInt( "b" ), (byte)action.GetInt( "a" ) ),
			Start = lua.Time,
			Seconds = MathF.Max( action.GetFloat( "m_fLife" ), MIN_SECONDS ),
			Width = action.GetFloat( "m_fWidth" ),
			EndWidth = action.GetFloat( "m_fEndWidth" ),
			Amplitude = action.GetFloat( "m_fAmplitude" ),
			From = from,
			To = to,
			Radius = radius
		} );
	}

	private void ShowSprite( Entity action, float seconds )
	{
		var brightness = (byte)Math.Clamp( action.GetInt( "m_nBrightness" ), 0, FULL );

		if ( sprites.Count < MAX_BEAMS && FindMaterial( action ) is { Texture: not null } material )
			sprites.Add( (material, action.GetVector( "m_vecOrigin" ), action.GetFloat( "m_fScale" ), new Paint( FULL, FULL, FULL, brightness ), lua.Time + seconds) );
	}

	private void Draw( TimedBeam beam )
	{
		var share = beam.Seconds <= 0 ? 1 : (float)((lua.Time - beam.Start) / beam.Seconds);
		var colour = beam.Colour with { Alpha = (byte)(beam.Colour.Alpha * Math.Clamp( 1 - share, 0, 1 )) };

		if ( beam.Radius is not { } radius )
		{
			DrawLine( beam.Material, beam.From(), beam.To(), beam.Width, beam.EndWidth, beam.Amplitude, colour );
			return;
		}

		var middle = beam.From();
		var size = radius.From + (radius.To - radius.From) * share;
		corners.Clear();

		for ( var i = 0; i <= RING_PARTS; i++ )
		{
			var (sin, cos) = MathF.SinCos( MathF.Tau * i / RING_PARTS );
			corners.Add( new StageCorner( middle + new Vector( cos, sin, 0 ) * size, beam.Width, (float)i / RING_PARTS, colour ) );
		}

		lua.Stage.DrawBeam( beam.Material, corners );
	}

	private void DrawLine( LuaMaterial material, Vector from, Vector to, float width, float end_width, float amplitude, Paint colour )
	{
		var parts = amplitude > 0 ? JAGGED_PARTS : 1;
		var length = Vector.Distance( from, to ) / TEXTURE_LENGTH;
		var random = new Random( (int)(lua.Time * JOLTS_A_SECOND) + (int)from.X );
		corners.Clear();

		for ( var i = 0; i <= parts; i++ )
		{
			var share = (float)i / parts;
			var jolt = i > 0 && i < parts ? new Vector( random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f ) * 2 * amplitude : Vector.Zero;
			corners.Add( new StageCorner( Vector.Lerp( from, to, share ) + jolt, width + (end_width - width) * share, length * share, colour ) );
		}

		lua.Stage.DrawBeam( material, corners );
	}

	private LuaMaterial FindMaterial( Entity entity )
	{
		return lua.Materials.Find( lua.Client.GetModelName( entity ) );
	}

	private Vector? FindEnd( Entity beam, int number )
	{
		return lua.GetEntityPlace( beam.GetInt( $"m_hAttachEntity.{number:000}" ), beam.GetInt( $"m_nAttachIndex.{number:000}" ) )?.Position;
	}

	private static Func<Vector> At( Vector place )
	{
		return () => place;
	}

	// returns where an entity is from then on, or a place while there is none, given both its number and an attachment in one
	private Func<Vector> On( int number, Vector place )
	{
		return () => lua.Client.Entities.Find( number & 0xFFF ) is { } entity && (number & 0xFFF) > 0 ? lua.GetAttachmentPlace( lua.Entities.Find( entity ), number >> 12 & 0xF ).Position : place;
	}
}
