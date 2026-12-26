using System;
using Vector = System.Numerics.Vector3;

// a light of a script or the engine that lasts a while, with values by gmod's names for them in lowercase
public sealed class LuaLight : LuaUserdata
{
	public Dictionary<string, LuaValue> Values { get; } = new();

	public override string Kind => "dlight_t";

	public override bool TryGet( in LuaValue key, out LuaValue value )
	{
		value = default;
		return key.String is { } name && Values.TryGetValue( name.Text.ToLowerInvariant(), out value );
	}

	public override bool TrySet( in LuaValue key, in LuaValue value )
	{
		if ( key.String is not { } name )
			return false;

		Values[name.Text.ToLowerInvariant()] = value;
		return true;
	}

	public float GetNumber( string name )
	{
		return Values.GetValueOrDefault( name ).TryNumber( out var number ) ? (float)number : 0;
	}

	public Vector GetVector( string name )
	{
		return Values.GetValueOrDefault( name ).Reference is LuaVector vector ? vector.Value : Vector.Zero;
	}
}

// a lamp that throws an image, whose changes show once a script updates it
public sealed class LuaProjector : LuaRecord
{
	public bool IsValid { get; set; } = true;

	// its values at the last update
	public Dictionary<string, LuaValue> Shown { get; set; } = new();
}

// how much of a place could be seen the last time a script asked
public sealed class LuaVisibility : LuaUserdata
{
	public float Share { get; set; }

	// what the last look for something in the way found, and when to look again
	public bool IsSeen { get; set; }
	public double Due { get; set; }

	public override string Kind => "pixelvis_handle_t";
}

// the lights that scripts, lamps and flashlights throw into the world
public sealed class LightApi
{
	private const int VISIBILITY_ID = 31;
	private const int LIGHT_ID = 32;
	private const int PROJECTOR_ID = 41;
	private const int MAX_LIGHTS = 32;
	private const int MAX_SMALL_LIGHTS = 64;
	private const int DIM_LIGHT = 4;
	private const float FULL = 255;
	private const float NORMAL_ATTENUATION = 100;
	private const float LIGHT_STRENGTH = 1;
	private const float PROJECTOR_STRENGTH = 24;
	private const float FLASHLIGHT_CONE = 53;
	private const float FLASHLIGHT_REACH = 750;
	private const float FLASHLIGHT_OFFSET = 12;
	private const uint MASK_OPAQUE = 0x4081;
	private const float VISIBILITY_SPEED = 10;
	private const double VISIBILITY_SECONDS = 0.05;

	// how many places are looked for in one frame, where the others wait for the next
	private const int MAX_LOOKS = 12;

	private readonly ClientLua lua;
	private readonly Dictionary<int, LuaLight> lights = new();
	private readonly Dictionary<int, LuaLight> small_lights = new();
	private readonly List<LuaProjector> projectors = new();
	private (int Frame, int Count) looks;

	public LightApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		api.Add( "Global.DynamicLight", call => call.Return( Make( call.Integer( 1 ), call[2].IsTrue ) ) );
		api.AddClass( "pixelvis_handle_t", VISIBILITY_ID );
		api.AddClass( "dlight_t", LIGHT_ID );
		api.Add( "util.GetPixelVisibleHandle", call => call.Return( new LuaVisibility { Meta = api.GetClass( "pixelvis_handle_t" ) } ) );
		api.Add( "util.PixelVisible", call => call.Return( Look( call.Object<LuaVisibility>( 3, "pixelvis_handle_t" ), call.Vector( 1 ), (float)call.Number( 2 ) ) ) );
		AddProjectors( api );
	}

	// shows every light in this frame
	public void Draw( IStage stage )
	{
		Draw( stage, lights );
		Draw( stage, small_lights );

		foreach ( var projector in projectors )
		{
			Draw( stage, projector );
		}

		foreach ( var player in lua.Entities.Players.Where( entity => entity.Source is { IsVisible: true } ) )
		{
			if ( ((int)EntityApi.GetNumber( player, "m_fEffects" ) & DIM_LIGHT) != 0 )
				DrawFlashlight( stage, player );
		}
	}

	// shows what a lamp of the map or the server throws
	public void DrawProjector( IStage stage, LuaEntity lamp )
	{
		var source = lamp.Source;

		if ( source.GetInt( "m_bState" ) == 0 || source.GetFloat( "m_flNearZ" ) <= 0 )
			return;

		var (position, angles) = lua.GetPlace( lamp );
		var texture = source.Get( "m_SpotlightTextureName" ).Text;
		stage.AddLight( new StageLight( position, source.GetVector( "m_LinearFloatLightColor" ) * PROJECTOR_STRENGTH, source.GetFloat( "m_flFarZ" ) )
		{
			Angles = angles,
			Cone = source.GetFloat( "m_flLightFOV" ),
			Texture = lua.Materials.FindTexture( texture ),
			HasShadows = source.GetInt( "m_bEnableShadows" ) != 0
		} );
	}

	// shows a light the map or the server put somewhere
	public void DrawLamp( IStage stage, LuaEntity lamp )
	{
		var source = lamp.Source;
		var (position, angles) = lua.GetPlace( lamp );
		var exponent = source.GetInt( "m_Exponent" );
		stage.AddLight( new StageLight( position, Unpack( EntityApi.GetColour( lamp ) ) * GetStrength( exponent ), source.GetFloat( "m_Radius" ) )
		{
			Angles = angles,
			Cone = source.GetFloat( "m_OuterAngle" ) * 2
		} );
	}

	// starts a light that no script made and that goes out by itself
	public void Flash( Vector position, Paint colour, int exponent, float radius, float seconds, float decay )
	{
		var light = Make( -1 - lights.Count % MAX_LIGHTS, false );
		(light.Values["pos"], light.Values["size"]) = (VectorApi.Make( lua.Api, position ), radius);
		(light.Values["r"], light.Values["g"], light.Values["b"]) = (colour.Red, colour.Green, colour.Blue);
		(light.Values["brightness"], light.Values["decay"], light.Values["dietime"]) = (exponent, decay, lua.Time + seconds);
	}

	private LuaLight Make( int index, bool is_small )
	{
		var all = is_small ? small_lights : lights;

		// a new one takes the place of one of those there are when there are too many
		if ( !all.ContainsKey( index ) && all.Count >= (is_small ? MAX_SMALL_LIGHTS : MAX_LIGHTS) )
			all.Remove( all.MinBy( pair => pair.Value.GetNumber( "dietime" ) ).Key );

		var light = new LuaLight { Meta = lua.Api.GetClass( "dlight_t" ) };
		light.Values["key"] = index;
		all[index] = light;
		return light;
	}

	private void Draw( IStage stage, Dictionary<int, LuaLight> all )
	{
		foreach ( var (index, light) in all.ToList() )
		{
			var size = light.GetNumber( "size" ) - light.GetNumber( "decay" ) * (float)lua.FrameTime;
			light.Values["size"] = size;

			if ( size <= 0 || light.GetNumber( "dietime" ) < lua.Time )
			{
				all.Remove( index );
				continue;
			}

			var direction = light.GetVector( "dir" );
			var colour = new Vector( light.GetNumber( "r" ), light.GetNumber( "g" ), light.GetNumber( "b" ) ) / FULL;
			stage.AddLight( new StageLight( light.GetVector( "pos" ), colour * GetStrength( light.GetNumber( "brightness" ) ), size )
			{
				Angles = SourceMath.GetAngles( direction ),
				Cone = direction == Vector.Zero ? 0 : light.GetNumber( "outerangle" ) * 2
			} );
		}
	}

	private void Draw( IStage stage, LuaProjector projector )
	{
		var values = projector.Shown;

		if ( values.GetValueOrDefault( "NearZ", 1 ).Number <= 0 )
			return;

		float Read( string name, float standard )
		{
			return values.TryGetValue( name, out var value ) && value.TryNumber( out var number ) ? (float)number : standard;
		}

		var paint = values.GetValueOrDefault( "Color" ).Table is { } table ? SurfaceApi.ReadColour( table ) : new Paint( 255, 255, 255 );
		var fading = (Read( "ConstantAttenuation", 0 ) + Read( "LinearAttenuation", NORMAL_ATTENUATION ) + Read( "QuadraticAttenuation", 0 )) / NORMAL_ATTENUATION;
		stage.AddLight( new StageLight( ReadVector( values, "Pos" ), new Vector( paint.Red, paint.Green, paint.Blue ) / FULL * (Read( "Brightness", 1 ) * fading * PROJECTOR_STRENGTH), Read( "FarZ", 0 ) )
		{
			Angles = ReadVector( values, "Angles" ),
			Cone = MathF.Max( Read( "HorizontalFOV", 0 ), Read( "VerticalFOV", 0 ) ),
			Texture = values.GetValueOrDefault( "Texture" ).Reference as LuaTexture,
			HasShadows = values.GetValueOrDefault( "EnableShadows", true ).IsTrue
		} );
	}

	private void DrawFlashlight( IStage stage, LuaEntity player )
	{
		var (position, angles) = lua.GetEyes( player );
		stage.AddLight( new StageLight( position + SourceMath.GetAxes( angles ).Forward * FLASHLIGHT_OFFSET, new Vector( PROJECTOR_STRENGTH ), FLASHLIGHT_REACH )
		{
			Angles = angles,
			Cone = FLASHLIGHT_CONE,
			HasShadows = true
		} );
	}

	private void AddProjectors( LuaApi api )
	{
		LuaProjector Get( LuaCall call )
		{
			return call.Object<LuaProjector>( 1, "ProjectedTexture" );
		}

		void Set( string name, Action<LuaCall, LuaProjector> set )
		{
			api.Add( $"ProjectedTexture:{name}", call =>
			{
				set( call, Get( call ) );
				return call.Return();
			} );
		}

		api.AddClass( "ProjectedTexture", PROJECTOR_ID );
		RecordApi.AddFields( lua, "ProjectedTexture", "Angles:Angle Brightness:1 Color:Color ConstantAttenuation EnableShadows:true FarZ HorizontalFOV LightWorld:true LinearAttenuation:100 NearZ:1 NoCull:false Orthographic:false Pos:Vector QuadraticAttenuation ShadowDepthBias ShadowFilter ShadowSlopeScaleDepthBias SkipShadowUpdates:false TargetEntity:Entity Texture:Texture TextureFrame VerticalFOV" );
		api.Add( "Global.ProjectedTexture", call =>
		{
			var projector = new LuaProjector { Meta = api.GetClass( "ProjectedTexture" ) };
			projectors.Add( projector );
			return call.Return( projector );
		} );
		api.Add( "ProjectedTexture:IsValid", call => call.Return( Get( call ).IsValid ) );
		Set( "SetFOV", ( call, projector ) => projector.Values["HorizontalFOV"] = projector.Values["VerticalFOV"] = call.Number( 2 ) );
		Set( "Update", ( _, projector ) => projector.Shown = new Dictionary<string, LuaValue>( projector.Values ) );
		Set( "Remove", ( _, projector ) =>
		{
			projector.IsValid = false;
			projectors.Remove( projector );
		} );
	}

	// returns how much of a place shows between everything in front of it, which changes smoothly
	public float Look( LuaVisibility visibility, Vector place, float size )
	{
		if ( looks.Frame != lua.FrameNumber )
			looks = (lua.FrameNumber, 0);

		if ( lua.Time >= visibility.Due && looks.Count < MAX_LOOKS )
		{
			looks.Count++;
			visibility.IsSeen = IsSeen( place, size );
			visibility.Due = lua.Time + VISIBILITY_SECONDS;
		}

		var step = (float)lua.FrameTime * VISIBILITY_SPEED;
		return visibility.Share = Math.Clamp( visibility.Share + (visibility.IsSeen ? step : -step), 0, 1 );
	}

	// returns true if nothing is between the player and a ball
	private bool IsSeen( Vector place, float size )
	{
		var eyes = lua.Stage.Stage is null ? lua.World.Eyes.Position : lua.Stage.Camera.Position;
		var way = place - eyes;
		var distance = way.Length();
		var end = distance > size ? eyes + way * ((distance - size) / distance) : eyes;
		var player = lua.Client.Player;
		return !lua.World.Trace( new TraceQuery( eyes, end, Vector.Zero, Vector.Zero, MASK_OPAQUE, false, entity => entity != player ) ).IsHit;
	}

	private static Vector ReadVector( Dictionary<string, LuaValue> values, string name )
	{
		return values.GetValueOrDefault( name ).Reference is LuaVector vector ? vector.Value : Vector.Zero;
	}

	// returns how strong a light of a brightness is, which doubles with each step
	private static float GetStrength( float brightness )
	{
		return MathF.Pow( 2, Math.Clamp( brightness, -10, 10 ) ) * LIGHT_STRENGTH;
	}

	private static Vector Unpack( uint colour )
	{
		return new Vector( colour & 255, colour >> 8 & 255, colour >> 16 & 255 ) / FULL;
	}
}
