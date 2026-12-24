using System;

// shows the shots and gestures the server reports, whoever makes them
public sealed class ActionView : Component
{
	private const float REACH = 8192f;
	private const string SHOTS = "CTEHL2MPFireBullets";
	private const string GESTURE = "CTEPlayerAnimEvent";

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

	// shows an event if its kind is known
	private void Show( Entity action )
	{
		if ( action.Class.Name == SHOTS )
			ShowShots( action );
		else if ( action.Class.Name == GESTURE )
			ShowGesture( action );
		else if ( logged.Add( action.Class.Name ) )
			Log.Info( $"world event not supported: {action.Class.Name}" );
	}

	// plays a gesture on a player other than this one, whose own weapon animates itself
	private void ShowGesture( Entity action )
	{
		if ( World.Find( action.GetInt( "m_hPlayer" ) ) is { IsLocal: false, Character: { } character } )
			character.Play( (PlayerGesture)action.GetInt( "m_iEvent" ) );
	}

	// shows where each bullet of a shot goes
	private void ShowShots( Entity action )
	{
		if ( World.Client.Entities.Find( action.GetInt( "m_iPlayer" ) ) is not { } shooter || World.Find( shooter.GetHandle() ) is not { } view )
			return;

		var weapon = view.IsLocal ? Player.ViewWeapon.Model : view.Character?.Weapon;
		var origin = (Vector3)action.GetVector( "m_vecOrigin" );
		var aim = Rotation.LookAt( action.GetVector( "m_vecDir" ) );
		var random = new Random( action.GetInt( "m_iSeed" ) );

		for ( var i = 0; i < action.GetInt( "m_iShots" ); i++ )
		{
			var side = GetSpread( random ) * action.GetFloat( "m_flSpread" );
			var rise = GetSpread( random ) * action.GetFloat( "m_flSpreadY" );
			var direction = (aim.Forward + aim.Right * side + aim.Up * rise).Normal;
			var hit = Scene.Trace.Ray( origin, origin + direction * REACH )
				.UseRenderMeshes( true )
				.IgnoreGameObjectHierarchy( view.GameObject )
				.IgnoreGameObjectHierarchy( Player.ViewWeapon.GameObject )
				.Run();

			if ( action.GetInt( "m_bDoTracers" ) != 0 && weapon.IsValid() )
				weapon.DoTracerEffect( hit.EndPosition );

			if ( action.GetInt( "m_bDoImpacts" ) != 0 && hit.Hit )
				BaseCombatWeapon.ImpactPrefab( hit.GameObject, hit.Surface, hit.EndPosition, hit.Normal, direction );
		}
	}

	// returns a number from -1 to 1 that is most often near 0
	private static float GetSpread( Random random )
	{
		return random.NextSingle() + random.NextSingle() - 1;
	}
}
