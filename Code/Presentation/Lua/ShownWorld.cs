using System;
using Sandbox.Rendering;
using Vector = System.Numerics.Vector3;

// the world as it looks right now, for gmod's lua to ask about
public sealed class ShownWorld : IGameWorld
{
	private const uint SOLID = 0x1;
	private const uint MONSTER = 0x2000000;
	private const uint STATIC_PROP = SOLID;
	private const float NORMAL_PITCH = 100;
	private const int AUTO_CHANNEL = 0;
	private const int SKY_FLAGS = 0x2 | 0x4;
	private const float SKY_DISTANCE = 60000;


	// what the map's materials are made of
	private readonly Dictionary<string, string> kinds = new();
	private readonly PlayerControl player;
	private readonly SoundView sounds;
	private readonly EffectView effects;
	private Fog fog;
	private Fog sky_fog;
	private readonly Dictionary<string, ShownModel> models = new( StringComparer.OrdinalIgnoreCase );

	private WorldView World => player.World;

	// the models lua draws itself
	public StageModels Models { get; set; }

	public ShownWorld( PlayerControl player, SoundView sounds, EffectView effects )
	{
		this.effects = effects;
		this.player = player;
		this.sounds = sounds;
	}

	public (Vector Position, Vector Angles, float FieldOfView) Eyes => (player.Eyes.Position, new Vector( player.Eyes.Angles.pitch, player.Eyes.Angles.yaw, player.Eyes.Angles.roll ), player.Eyes.FieldOfView);
	public bool IsPlayerShown => World.ShowsPlayer;

	public bool HidesViewModel
	{
		get => player.ViewWeapon.IsHidden;
		set => player.ViewWeapon.IsHidden = value;
	}

	public Vector Shade => player.Scene.Get<DirectionalLight>() is { } sun ? ToVector( sun.SkyColor ) : Vector.One;
	public Vector? SunWay => player.Scene.Get<DirectionalLight>() is { } sun ? sun.WorldRotation.Forward : null;

	public Vector GetLight( Vector point )
	{
		if ( player.Scene.Get<DirectionalLight>() is not { } sun )
			return Shade;

		var sky = point - (Vector)sun.WorldRotation.Forward * SKY_DISTANCE;
		var trace = Trace( new TraceQuery( point, sky, Vector.Zero, Vector.Zero, SOLID, false, null ) );
		return Vector.Clamp( Shade + (trace.Fraction == 1 || (trace.SurfaceFlags & SKY_FLAGS) != 0 ? ToVector( sun.LightColor ) : Vector.Zero), Vector.Zero, Vector.One );
	}

	public void SetFog( WorldFog? fog )
	{
		if ( this.fog is null && fog is null )
			return;

		this.fog ??= MakeFog( player.Scene.Camera.GameObject );
		this.fog.Enabled = fog is not null;
		Set( this.fog, fog );
	}

	public bool HasSkyRoom => player.Scene.Get<Skybox3D>().IsValid();

	public void SetSkyFog( WorldFog? fog )
	{
		if ( player.Scene.Get<Skybox3D>() is not { } room )
			return;

		if ( !sky_fog.IsValid() )
		{
			sky_fog = MakeFog( player.Scene.Camera.GameObject );
			sky_fog.Enabled = false;
		}

		// the room has the map's fog unless it is given one, even if that hides nothing
		room.FogOverride = sky_fog;
		Set( sky_fog, fog );
	}

	private static void Set( Fog shown, WorldFog? fog )
	{
		shown.MaximumOpacity = fog?.Density ?? 0;

		if ( fog is not { } air )
			return;

		shown.Color = new Color( air.Colour.X, air.Colour.Y, air.Colour.Z );
		shown.DistanceRange = new Vector2( air.Start, air.End );
	}

	// adds fog in one colour that leaves the sky as it is, like gmod's
	private static Fog MakeFog( GameObject camera )
	{
		var fog = camera.AddComponent<Fog>();
		fog.Mode = FogMode.Distance;
		fog.ColorSource = FogColorSource.Constant;
		fog.SunLightingEnabled = false;
		fog.SkyAffect = 0;
		return fog;
	}

	private static Vector ToVector( Color colour )
	{
		return new Vector( colour.r, colour.g, colour.b );
	}

	public (Vector Position, Vector Angles) GetPlace( Entity entity )
	{
		if ( World.FindIndex( entity.Index ) is not { } view )
			return (entity.GetVector( "m_vecOrigin" ), entity.GetVector( "m_angRotation" ));

		if ( view.IsAtRest )
			return view.RestPlace ??= Describe( view.GetTransform( World.ShownTime ) ).Value;

		var place = view.GetTransform( World.ShownTime );

		if ( view.IsLocal && player.Prediction.IsActive )
			place.Position = player.Prediction.Origin;

		return (place.Position, ToVector( place.Rotation ));
	}

	public Vector GetVelocity( Entity entity )
	{
		if ( World.FindIndex( entity.Index ) is not { } view )
			return Vector.Zero;

		return view.IsLocal && player.Prediction.IsActive ? player.Prediction.Velocity : view.Velocity;
	}

	public int ForeseeFlags( int flags )
	{
		return player.Prediction is { IsActive: true } prediction ? prediction.Foresee( flags ) : flags;
	}

	public (Vector Position, Vector Angles)? GetBone( LuaEntity entity, string bone )
	{
		if ( entity.Source is null )
			return Describe( World.Corpses.Find( entity )?.GetBone( bone ) ?? Models?.GetBone( entity, bone ) );

		if ( entity == SequenceApi.GetViewModel( World.Lua ) )
			return Describe( player.ViewWeapon.Real?.GetBone( bone ) );

		return Describe( World.FindIndex( entity.Index )?.GetBone( bone ) ?? FindHolder( entity )?.GetWeaponBone( bone ) );
	}

	public (Vector Position, Vector Angles)? GetAttachment( LuaEntity entity, string attachment )
	{
		if ( entity.Source is null )
			return Describe( World.Corpses.Find( entity )?.GetAttachment( attachment ) ?? Models?.GetAttachment( entity, attachment ) );

		if ( entity == SequenceApi.GetViewModel( World.Lua ) )
			return Describe( player.ViewWeapon.Real?.GetAttachment( attachment ) );

		return Describe( World.FindIndex( entity.Index )?.GetAttachment( attachment ) );
	}

	// returns the person whose hand a weapon is in, or null
	private CharacterView FindHolder( LuaEntity weapon )
	{
		return weapon.Kind == "Weapon" && World.Find( weapon.Source.GetInt( "m_hOwner" ) ) is { Character: { } character } holder && World.Client.Entities.FindHandle( holder.Entity.GetInt( "m_hActiveWeapon" ) ) == weapon.Source ? character : null;
	}

	private static (Vector Position, Vector Angles)? Describe( Transform? place )
	{
		return place is { } found ? (found.Position, ToVector( found.Rotation )) : null;
	}

	public LuaEntity LeaveBody( LuaEntity entity )
	{
		return entity.Source is not null && World.FindIndex( entity.Index ) is { } view ? World.Corpses.Add( view )?.Lua : null;
	}

	public TraceHit Trace( in TraceQuery query )
	{
		var trace = new MoveTrace( query.End );
		var half = (query.Maxs - query.Mins) / 2;
		var middle = (query.Maxs + query.Mins) / 2;
		var (start, end) = (query.Start + middle, query.End + middle);

		if ( !query.IgnoresWorld )
			World.Map.Collision.Clip( ref trace, start, end, half, (int)query.Mask );

		// what is behind the wall that was hit no longer matters
		var reach = Vector.Lerp( start, end, trace.Fraction );
		var low = Vector.Min( start, reach ) - half - Vector.One;
		var high = Vector.Max( start, reach ) + half + Vector.One;

		if ( !query.IgnoresWorld && (query.Mask & STATIC_PROP) != 0 )
		{
			foreach ( var shape in World.Map.PropShapes.FindAlong( start, reach, half + Vector.One ) )
			{
				shape.Clip( ref trace, start, end, half );
			}
		}

		Entity found = null;

		foreach ( var view in query.Filter is null ? [] : World.FindSolidAlong( start, reach, half + Vector.One ) )
		{
			if ( (query.Mask & (IsAlive( view.Entity ) ? MONSTER : SOLID)) == 0 )
				continue;

			var before = (trace.Fraction, trace.IsStuck);
			var last = trace;
			view.Clip( ref trace, start, end, half, low, high );

			if ( (trace.Fraction, trace.IsStuck) == before )
				continue;

			// asking lua is slow, so only what is actually hit is asked about
			if ( query.Filter( view.Entity ) )
				found = view.Entity;
			else
				trace = last;
		}

		var is_hit = trace.Fraction < 1 || trace.IsStuck;
		var contents = !is_hit ? 0 : found is null || !IsAlive( found ) ? SOLID : MONSTER;
		var hit = new TraceHit( trace.Fraction, trace.Normal, is_hit, trace.IsStuck, found, "", contents );

		if ( found is not null )
			return hit with { Surface = GetSurface( World.FindIndex( found.Index ) ) };

		if ( trace.Surface < 0 || trace.Surface >= World.Map.Collision.Covers.Count )
			return hit;

		var cover = World.Map.Collision.Covers[trace.Surface];

		if ( !kinds.TryGetValue( cover.Material, out var kind ) )
			kinds[cover.Material] = kind = GroundKind.GetGmodName( cover.Material, World.Content.Files, World.Lua.Surfaces );

		return hit with { Texture = trace.IsTerrain ? TraceHit.TERRAIN : cover.Material.ToUpperInvariant(), SurfaceFlags = cover.Flags, Surface = kind };
	}

	// returns what an entity is made of, as far as its model says
	private string GetSurface( EntityView view )
	{
		if ( IsAlive( view.Entity ) )
			return Surfaces.FLESH;

		var given = view.Real?.Details.Solids.FirstOrDefault().Surface ?? "";
		return World.Lua.Surfaces.Find( given )?.Name ?? GroundKind.Find( given.Length > 0 ? given : view.ModelName ).GmodName;
	}

	public uint GetContents( Vector point )
	{
		return (uint)World.Map.Collision.GetContents( point );
	}

	public IModelInfo FindModel( string path )
	{
		if ( models.TryGetValue( path, out var known ) )
			return known;

		if ( World.Content.Models.Find( path ) is { } real )
			return models[path] = new ShownModel( real );

		return StandInProps.GetSize( path ) is { } size ? models[path] = new ShownModel( size, StandInSkeleton.Find( path ) ) : null;
	}

	public List<BspFace> GetMapFaces( int model )
	{
		return World.Map.GetFaces( model );
	}

	public void Break( in PieceRequest request )
	{
		World.Debris.Break( request );
	}

	public void ShowCaption( string text, float seconds )
	{
		player.Captions.Add( text, LuaText.FromBytes( text ), seconds );
	}

	public void ShowSoundCaption( string sound, string file )
	{
		player.Captions.Show( sound, (float)GetSoundLength( file ) );
	}

	public IGameSound PlaySound( in SoundRequest request )
	{
		var is_somewhere = request.Position is not null || request.Source is not null;
		return sounds.Play( new SoundCue
		{
			Path = request.Path,
			Entity = request.Source?.Index ?? 0,
			Origin = request.Position ?? (request.Source is { } source ? World.Lua.GetPlace( source ).Position : Vector.Zero),
			Level = is_somewhere ? (int)request.Level : 0,
			Pitch = request.Pitch / NORMAL_PITCH,
			Volume = request.Volume,
			Channel = is_somewhere ? request.Channel : AUTO_CHANNEL
		} );
	}

	public void StopSound( string name, LuaEntity source )
	{
		sounds.Stop( name, source.Index );
	}

	public void MakeSound( string name, short[] samples, int rate, int loop_start )
	{
		World.Content.Sounds.Add( name, samples, rate, loop_start );
	}

	public IGameSound OpenSound( string path, bool is_online, bool has_place )
	{
		return is_online ? new StreamedSound( path, has_place ) : sounds.Open( path, has_place );
	}

	public double GetSoundLength( string name )
	{
		return sounds.GetLength( name );
	}

	public void ShowEffect( in EffectRequest request )
	{
		effects.Show( request );
	}

	public void ShowDecal( in DecalRequest request )
	{
		effects.Show( request );
	}

	public int RemoveDecals( LuaEntity entity )
	{
		return effects.RemoveDecals( entity );
	}

	public int RemoveDecals( Vector place, float distance, int limit )
	{
		return effects.RemoveDecals( place, distance, limit );
	}

	public IGameParticles StartParticles( string name )
	{
		return NamedParticles.Start( name, World.GameObject );
	}

	public void PlayGesture( Entity entity, PlayerGesture gesture )
	{
		World.FindIndex( entity.Index )?.Character?.Play( gesture );
	}

	public void PlayGesture( Entity entity, Gesture gesture )
	{
		World.FindIndex( entity.Index )?.Character?.Play( gesture );
	}

	// returns true for players and npcs, which traces can leave out
	private static bool IsAlive( Entity entity )
	{
		return entity.Class.FindSlot( "m_lifeState" ) >= 0 || entity.Class.FindSlot( "m_bPerformAvoidance" ) >= 0;
	}

	// returns angles the way gmod orders them
	public static Vector ToVector( Rotation rotation )
	{
		var angles = rotation.Angles();
		return new Vector( angles.pitch, angles.yaw, angles.roll );
	}
}

// what lua can know of a model that is shown
public sealed class ShownModel : IModelInfo
{
	private const float PART_MASS = 6;

	public Vector Mins { get; }
	public Vector Maxs { get; }
	public int SkinCount { get; } = 1;
	public IReadOnlyList<string> Bones { get; } = [];
	public IReadOnlyList<string> Attachments { get; } = [];
	public IReadOnlyDictionary<int, SequenceInfo> Sequences { get; } = new Dictionary<int, SequenceInfo>();
	public IReadOnlyList<(string Name, int Count)> BodyGroups { get; } = [];
	public MdlDetails Details { get; } = MdlDetails.NONE;

	// describes a model the server gave
	public ShownModel( ContentModel model ) : this( model.Model.Bounds )
	{
		SkinCount = Math.Max( model.Model.MaterialGroupCount, 1 );
		Bones = model.Model.Bones.AllBones.Select( bone => bone.Name ).ToList();
		Attachments = model.Model.Attachments.All.Select( attachment => attachment.Name ).ToList();
		Sequences = model.Sequences;
		BodyGroups = model.BodyGroups;
		Details = model.Details;
	}

	// describes a model of which only the size is known
	public ShownModel( BBox size, StandInSkeleton skeleton = null )
	{
		if ( skeleton is not null )
		{
			Bones = skeleton.Bones;
			Attachments = skeleton.Attachments;
			Details = new MdlDetails { Solids = skeleton.Solids.Select( bone => new MdlSolid( bone, PART_MASS, "flesh" ) ).ToList() };
		}

		Mins = size.Mins;
		Maxs = size.Maxs;
	}
}
