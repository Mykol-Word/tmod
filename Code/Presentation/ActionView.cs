using System;

// how many bullets leave a weapon at once, and how far from where it aims sideways and up
public readonly record struct Shot( int Count, float Spread, float Rise );

// shows the shots and gestures the server reports, whoever makes them
public sealed class ActionView : Component
{
	private const float REACH = 8192f;
	private const string SHOTS = "CTEHL2MPFireBullets";
	private const string GESTURE = "CTEPlayerAnimEvent";
	private const string DISPATCH = "CTEEffectDispatch";
	private const string PARTICLES = "ParticleEffect";
	private const string DECAL = "Decal";
	private const string LIGHT = "CTEDynamicLight";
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

	public PlayerControl Player { get; set; }

	private WorldView World => Player.World;

	protected override void OnStart()
	{
		World.Client.OnWorldEvent += Show;
	}

	protected override void OnDestroy()
	{
		World.Client.OnWorldEvent -= Show;
	}

	protected override void OnUpdate()
	{
		while ( World.Client.MapDecals.TryDequeue( out var mark ) )
		{
			ShowDecal( mark.Decal, mark.Place, mark.Entity, true );
		}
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

		if ( name == PARTICLES )
			name = World.Client.GetParticleName( action.GetInt( "m_nHitBox" ) );

		if ( name.Length == 0 )
		{
			if ( logged.Add( DISPATCH ) )
				Log.Info( $"effect without a name not supported: number {action.GetInt( "m_iEffectName" )}, particles {action.GetInt( "m_nHitBox" )}" );

			return;
		}

		Play( new EffectRequest( name, ReadVector( action, "m_vOrigin" ) )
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
		} );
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

	// plays a gesture on a player other than this one, whose own weapon animates itself
	private void ShowGesture( Entity action )
	{
		if ( World.Find( action.GetInt( "m_hPlayer" ) ) is not { IsLocal: false, Character: { } character } view )
			return;

		var gesture = (PlayerGesture)action.GetInt( "m_iEvent" );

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

		var shot = new Shot( action.GetInt( "m_iShots" ), action.GetFloat( "m_flSpread" ), action.GetFloat( "m_flSpreadY" ) );
		ShowBullets( view, action.GetVector( "m_vecOrigin" ), action.GetVector( "m_vecDir" ), shot, action.GetInt( "m_iSeed" ), action.GetInt( "m_bDoTracers" ) != 0, action.GetInt( "m_bDoImpacts" ) != 0 );
	}

	// shows a shot of the player's own, which the server leaves to this side
	public void ShowOwnShot( Shot shot )
	{
		if ( World.FindIndex( World.Client.PlayerIndex ) is { } view )
			ShowBullets( view, Player.Eyes.Position, Player.Eyes.Angles.Forward, shot, Game.Random.Int( int.MaxValue - 1 ), true, true );
	}

	private void ShowBullets( EntityView view, Vector3 origin, Vector3 forward, Shot shot, int seed, bool has_tracers, bool has_impacts )
	{
		var weapon = (view.IsLocal || view == World.Watched) && !World.ShowsPlayer ? Player.ViewWeapon.Model : view.Character?.Weapon;
		var aim = Rotation.LookAt( forward );
		var random = new Random( seed );

		for ( var i = 0; i < shot.Count; i++ )
		{
			var side = GetSpread( random ) * shot.Spread;
			var rise = GetSpread( random ) * shot.Rise;
			var direction = (aim.Forward + aim.Right * side + aim.Up * rise).Normal;
			var hit = Scene.Trace.Ray( origin, origin + direction * REACH )
				.UseRenderMeshes( true )
				.IgnoreGameObjectHierarchy( view.GameObject )
				.IgnoreGameObjectHierarchy( Player.ViewWeapon.GameObject )
				.Run();

			if ( has_tracers && weapon.IsValid() )
				weapon.DoTracerEffect( hit.EndPosition );

			if ( has_impacts && hit.Hit )
				BaseCombatWeapon.ImpactPrefab( hit.GameObject, hit.Surface, hit.EndPosition, hit.Normal, direction );
		}
	}

	// returns a number from -1 to 1 that is most often near 0
	private static float GetSpread( Random random )
	{
		return random.NextSingle() + random.NextSingle() - 1;
	}
}
