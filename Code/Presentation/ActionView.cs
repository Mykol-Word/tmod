using System;

// how many bullets leave a weapon at once, and how far from where it aims sideways and up
public readonly record struct Shot( int Count, float Spread, float Rise )
{
	// true for what hits by hand, only what is near
	public bool IsMelee { get; init; }

	// one bullet in this many leaves a tracer, or none if that is 0
	public int TracerEvery { get; init; }
}

// shows the shots and gestures the server reports, whoever makes them
public sealed class ActionView : Component
{
	private const float REACH = 8192f;
	private const float MELEE_REACH = 75f;
	private const string SHOTS = "CTEHL2MPFireBullets";
	private const string TRACER = "Tracer";
	private const string GESTURE = "CTEPlayerAnimEvent";
	private const string DISPATCH = "CTEEffectDispatch";
	private const string PARTICLES = "ParticleEffect";
	private const int ON_ENTITY = 1;
	private const string DECAL = "Decal";
	private const string LIGHT = "CTEDynamicLight";
	private const string PIECE = "CTEPhysicsProp";
	private const string BREAKING = "CTEBreakModel";
	private const string SHATTERING = "CTEShatterSurface";
	private const string BUBBLES = "CTEBubbles";
	private const string BUBBLE_TRAIL = "CTEBubbleTrail";
	private const int BREAKS = 1;
	private const int GLASS = 0;
	private const int MAX_PIECES = 32;
	private const float PIECE_SIZE = 12;
	private const float PIECE_SPIN = 4;
	private const float REACH_NEAR = 8f;

	// events for one effect each, by the name that effect also goes by
	private static readonly Dictionary<string, string> SHAPES = new()
	{
		["CTEExplosion"] = "Explosion",
		["CTEGaussExplosion"] = "Sparks",
		["CTESparks"] = "Sparks",
		["CTEMetalSparks"] = "MetalSpark",
		["CTEArmorRicochet"] = "Ricochet",
		["CTEEnergySplash"] = "Sparks",
		["CTEDust"] = "Dust",
		["CTESmoke"] = "Smoke",
		["CTEBloodStream"] = "BloodStream",
		["CTEBloodSprite"] = "BloodSprite",
		["CTEMuzzleFlash"] = "MuzzleFlash"
	};

	private static readonly Vector3[] SIDES = [Vector3.Up, Vector3.Down, Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Backward];

	private readonly HashSet<string> logged = new();
	private ImpactSounds impacts;
	private int fired;

	public PlayerControl Player { get; set; }

	private WorldView World => Player.World;

	protected override void OnStart()
	{
		impacts = new ImpactSounds( World );
		World.Client.OnWorldEvent += Show;
		World.Client.OnMarksRemoved += RemoveMarks;
	}

	protected override void OnDestroy()
	{
		World.Client.OnWorldEvent -= Show;
		World.Client.OnMarksRemoved -= RemoveMarks;
	}

	protected override void OnUpdate()
	{
		PlayerActionApi.FollowTaunt( World.Lua );
		PlayerActionApi.FollowClasses( World.Lua );
		WeaponApi.FollowOwners( World.Lua );

		while ( World.Client.MapDecals.TryDequeue( out var mark ) )
		{
			ShowDecal( mark.Decal, mark.Place, mark.Entity, true );
		}
	}

	private void RemoveMarks( int entity )
	{
		World.Lua.World.RemoveDecals( World.Lua.Entities.Find( World.Client.Entities.Find( entity ) ) );
	}

	// shows an event if its kind is known
	private void Show( Entity action )
	{
		var name = action.Class.Name;

		if ( name == SHOTS )
			ShowShots( action );
		else if ( name == GESTURE )
			ShowGesture( action );
		else if ( name == DISPATCH )
			ShowNamed( action );
		else if ( name.EndsWith( DECAL ) )
			ShowDecal( action );
		else if ( name == LIGHT )
			ShowLight( action );
		else if ( name == PIECE )
			ShowPiece( action );
		else if ( name == BREAKING )
			ShowBreaking( action );
		else if ( name == SHATTERING )
			ShowShattering( action );
		else if ( name is BUBBLES or BUBBLE_TRAIL )
			ShowBubbles( action, name );
		else if ( World.Lua.Beams.Show( action ) )
			return;
		else if ( SHAPES.TryGetValue( name, out var effect ) )
			Play( ReadShape( action, effect ) );
		else if ( logged.Add( name ) )
			Log.Info( $"world event not supported: {name}" );
	}

	private void Play( EffectRequest request )
	{
		World.Lua.Effects.Play( request.Name, request );
	}

	// shows an effect the server gives by its name, which can be one of lua's
	private void ShowNamed( Entity action )
	{
		var name = World.Client.GetEffectName( action.GetInt( "m_iEffectName" ) );

		var is_system = name == PARTICLES;

		if ( is_system )
			name = World.Client.GetParticleName( action.GetInt( "m_nHitBox" ) );

		if ( name.Length == 0 )
		{
			if ( logged.Add( DISPATCH ) )
				Log.Info( $"effect without a name not supported: number {action.GetInt( "m_iEffectName" )}, particles {action.GetInt( "m_nHitBox" )}" );

			return;
		}

		var request = new EffectRequest( name, ReadVector( action, "m_vOrigin" ) )
		{
			Start = ReadVector( action, "m_vStart" ),
			Normal = action.GetVector( "m_vNormal" ),
			Angles = action.GetVector( "m_vAngles" ),
			Entity = World.Lua.Entities.FindIndex( action.GetInt( "entindex" ) ),
			Attachment = action.GetInt( "m_nAttachmentIndex" ),
			Scale = action.GetFloat( "m_flScale" ),
			Magnitude = action.GetFloat( "m_flMagnitude" ),
			Radius = action.GetFloat( "m_flRadius" ),
			Flags = action.GetInt( "m_fFlags" ),
			Colour = action.GetInt( "m_nColor" ),
			SurfaceProperty = action.GetInt( "m_nSurfaceProp" ),
			DamageType = action.GetInt( "m_nDamageType" ),
			HitBox = action.GetInt( "m_nHitBox" )
		};

		if ( !is_system || !World.Lua.ParticleSystems.TryShow( request, (request.Flags & ON_ENTITY) != 0 ) )
			Play( request );
	}

	// throws a prop, or the pieces it breaks into
	private void ShowPiece( Entity action )
	{
		var piece = new PieceRequest( World.Client.GetModelName( action ), action.GetVector( "m_vecOrigin" ), ReadAngles( action ), action.GetVector( "m_vecVelocity" ) )
		{
			Skin = action.GetInt( "m_nSkin" ),
			Scale = action.GetFloat( "m_fModelScale" ) is > 0 and var scale ? scale : 1,
			Colour = Paint.Unpack( (uint)action.GetInt( "m_clrRender" ) )
		};

		if ( (action.GetInt( "m_nFlags" ) & BREAKS) != 0 )
			World.Debris.Break( piece );
		else
			World.Debris.Add( piece );
	}

	// throws pieces all over the space that something of the map took up
	private void ShowBreaking( Entity action )
	{
		var size = (Vector3)action.GetVector( "m_vecSize" );
		var count = action.GetInt( "m_nCount" );

		if ( count == 0 )
			count = (int)((size.x * size.y + size.y * size.z + size.z * size.x) / (3 * PIECE_SIZE * PIECE_SIZE)).Clamp( 1, MAX_PIECES );

		var angles = ReadAngles( action );
		var turn = Rotation.From( angles.X, angles.Y, angles.Z );
		var spread = action.GetInt( "m_nRandomization" );

		for ( var i = 0; i < Math.Min( count, MAX_PIECES ); i++ )
		{
			var place = (Vector3)action.GetVector( "m_vecOrigin" ) + turn * (new Vector3( GetSide(), GetSide(), GetSide() ) * size / 2);
			var way = new Vector3( GetSide(), GetSide(), Game.Random.Float() ) * spread;
			World.Debris.Add( new PieceRequest( World.Client.GetModelName( action ), place, angles, (Vector3)action.GetVector( "m_vecVelocity" ) + way )
			{
				Spin = new Vector3( GetSide(), GetSide(), GetSide() ) * PIECE_SPIN,
				Body = Game.Random.Int( byte.MaxValue ),
				Seconds = action.GetFloat( "m_fTime" ) + Game.Random.Float()
			} );
		}
	}

	// throws the shards of a window or tiled wall, or of one panel of it
	private void ShowShattering( Entity action )
	{
		var angles = action.GetVector( "m_vecAngles" );
		var corner = new Transform( action.GetVector( "m_vecOrigin" ), Rotation.From( angles.X, angles.Y, angles.Z ) );
		var size = new Vector2( action.GetFloat( "m_flWidth" ), action.GetFloat( "m_flHeight" ) );
		var piece = action.GetFloat( "m_flShardSize" );

		if ( !corner.IsValid || !(piece > 0) || !(size.x is > 0 and < REACH) || !(size.y is > 0 and < REACH) )
			return;

		var colour = new Color32( (byte)action.GetInt( "m_uchFrontColor[0]" ), (byte)action.GetInt( "m_uchFrontColor[1]" ), (byte)action.GetInt( "m_uchFrontColor[2]" ) );
		Shards.Show( corner, size, piece, action.GetVector( "m_vecForce" ), action.GetVector( "m_vecForcePos" ), action.GetInt( "m_nSurfaceType" ) == GLASS, colour ).SetParent( World.GameObject );
	}

	private void ShowBubbles( Entity action, string name )
	{
		var (start, end) = (action.GetVector( "m_vecMins" ), action.GetVector( "m_vecMaxs" ));
		World.Lua.World.ShowEffect( new EffectRequest( name == BUBBLES ? EffectApi.BUBBLES : EffectApi.BUBBLE_TRAIL, end )
		{
			Start = start,
			Magnitude = action.GetInt( "m_nCount" ),
			Radius = name == BUBBLES ? action.GetFloat( "m_fHeight" ) : action.GetFloat( "m_flWaterZ" ) - (start.Z + end.Z) / 2,
			Scale = action.GetFloat( "m_fSpeed" )
		} );
	}

	private static float GetSide()
	{
		return Game.Random.Float( -1, 1 );
	}

	private static System.Numerics.Vector3 ReadAngles( Entity action )
	{
		return ReadVector( action, "m_angRotation" );
	}

	private void ShowLight( Entity action )
	{
		var colour = new Paint( (byte)action.GetInt( "r" ), (byte)action.GetInt( "g" ), (byte)action.GetInt( "b" ) );
		World.Lua.Lights.Flash( action.GetVector( "m_vecOrigin" ), colour, action.GetInt( "exponent" ), action.GetFloat( "m_fRadius" ), action.GetFloat( "m_fTime" ), action.GetFloat( "m_fDecay" ) );
	}

	// returns an effect that has an event of its own as if it had been given by name
	private static EffectRequest ReadShape( Entity action, string name )
	{
		var type = action.Class;
		var place = type.FindSlot( "m_vecPos" ) >= 0 ? action.GetVector( "m_vecPos" ) : type.FindSlot( "m_vecOrigin" ) >= 0 ? action.GetVector( "m_vecOrigin" ) : ReadVector( action, "m_vecOrigin" );
		var direction = type.FindSlot( "m_vecDir" ) >= 0 ? action.GetVector( "m_vecDir" ) : type.FindSlot( "m_vecDirection" ) >= 0 ? action.GetVector( "m_vecDirection" ) : default;

		return new EffectRequest( name, place )
		{
			Normal = direction,
			Magnitude = type.FindSlot( "m_nMagnitude" ) >= 0 ? action.GetInt( "m_nMagnitude" ) : 0,
			Flags = type.FindSlot( "m_nFlags" ) >= 0 ? action.GetInt( "m_nFlags" ) : 0
		};
	}

	// puts a decal the server names on the surface at its place
	private void ShowDecal( Entity action )
	{
		if ( action.Class.FindSlot( "m_nIndex" ) < 0 )
			return;

		ShowDecal( action.GetInt( "m_nIndex" ), action.GetVector( "m_vecOrigin" ), action.Class.FindSlot( "m_nEntity" ) >= 0 ? action.GetInt( "m_nEntity" ) : 0 );
	}

	private void ShowDecal( int decal, Vector3 place, int entity, bool is_part_of_map = false )
	{
		World.Lua.World.ShowDecal( new DecalRequest( World.Client.GetDecalName( decal ), place, FindNormal( place ), World.Lua.Entities.FindIndex( entity ) ) { IsPartOfMap = is_part_of_map } );
	}

	// returns the way the nearest surface to a point faces
	private Vector3 FindNormal( Vector3 point )
	{
		return SIDES.Select( side => Scene.Trace.Ray( point + side * REACH_NEAR, point - side * REACH_NEAR ).UseRenderMeshes( true ).Run() )
			.Where( hit => hit.Hit && !hit.StartedSolid )
			.OrderBy( hit => hit.EndPosition.DistanceSquared( point ) )
			.Select( hit => hit.Normal )
			.FirstOrDefault( Vector3.Up );
	}

	private static System.Numerics.Vector3 ReadVector( Entity action, string name )
	{
		return new( action.GetFloat( $"{name}[0]" ), action.GetFloat( $"{name}[1]" ), action.GetFloat( $"{name}[2]" ) );
	}

	// plays a gesture on a player, leaving out what this one's own weapon and gamemode do by themselves
	private void ShowGesture( Entity action )
	{
		if ( World.Find( action.GetInt( "m_hPlayer" ) ) is not { Character: { } character } view )
			return;

		var gesture = (PlayerGesture)action.GetInt( "m_iEvent" );

		if ( view.IsLocal && !PlayerActionApi.IsCustom( (int)gesture ) )
			return;

		if ( view == World.Watched )
			Player.ViewWeapon.ShowGesture( gesture );

		// the gamemode plays all others by itself
		if ( gesture == PlayerGesture.Jump )
			character.Play( gesture );

		PlayerActionApi.Animate( World.Lua, World.Lua.Entities.Find( view.Entity ), (int)gesture, action.GetInt( "m_nData" ) );
	}

	// shows where each bullet of a shot goes
	private void ShowShots( Entity action )
	{
		if ( World.Client.Entities.Find( action.GetInt( "m_iPlayer" ) ) is not { } shooter || World.Find( shooter.GetHandle() ) is not { } view )
			return;

		var shot = new Shot( action.GetInt( "m_iShots" ), action.GetFloat( "m_flSpread" ), action.GetFloat( "m_flSpreadY" ) ) { TracerEvery = action.GetInt( "m_bDoTracers" ) };
		ShowBullets( view, action.GetVector( "m_vecOrigin" ), action.GetVector( "m_vecDir" ), shot, action.GetInt( "m_iSeed" ), action.GetInt( "m_bDoImpacts" ) != 0 );
	}

	// shows a shot of the player's own, which the server leaves to this side
	public void ShowOwnShot( Shot shot )
	{
		if ( World.FindIndex( World.Client.PlayerIndex ) is { } view && BulletApi.Allows( World.Lua, World.Lua.LocalPlayer, shot.Count, new( shot.Spread, shot.Rise, 0 ) ) )
			ShowBullets( view, Player.Eyes.Position, Player.Eyes.Angles.Forward, shot, Game.Random.Int( int.MaxValue - 1 ), true );
	}

	private void ShowBullets( EntityView view, Vector3 origin, Vector3 forward, Shot shot, int seed, bool has_impacts )
	{
		var is_energy = World.Client.Entities.FindHandle( view.Entity.GetInt( "m_hActiveWeapon" ) ) is { } weapon && World.Client.GetClassName( weapon ) == EnergyLook.GUN;
		var aim = Rotation.LookAt( forward );
		var random = new Random( seed );
		impacts.BeginShot();

		for ( var i = 0; i < shot.Count; i++ )
		{
			var side = GetSpread( random ) * shot.Spread;
			var rise = GetSpread( random ) * shot.Rise;
			var direction = (aim.Forward + aim.Right * side + aim.Up * rise).Normal;
			var hit = Scene.Trace.Ray( origin, origin + direction * (shot.IsMelee ? MELEE_REACH : REACH) )
				.UseRenderMeshes( true )
				.IgnoreGameObjectHierarchy( view.GameObject )
				.IgnoreGameObjectHierarchy( Player.ViewWeapon.GameObject )
				.Run();

			if ( shot.TracerEvery > 0 && fired++ % shot.TracerEvery == 0 )
				Play( new EffectRequest( is_energy ? EnergyLook.TRACER : TRACER, hit.EndPosition ) { Start = origin, Entity = World.Lua.Entities.Find( view.Entity ) } );

			if ( !has_impacts || !hit.Hit )
				continue;

			BaseCombatWeapon.ImpactPrefab( hit.GameObject, hit.Surface, hit.EndPosition, hit.Normal, direction );
			impacts.Play( origin, hit.EndPosition, view.Entity );

			if ( is_energy )
				Play( new EffectRequest( EnergyLook.IMPACT, hit.EndPosition ) { Normal = hit.Normal } );
		}
	}

	// returns a number from -1 to 1 that is most often near 0
	private static float GetSpread( Random random )
	{
		return random.NextSingle() + random.NextSingle() - 1;
	}
}
