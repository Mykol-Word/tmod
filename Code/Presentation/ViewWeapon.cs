// shows the player's own weapon with sandbox mode's view models, playing what the server says it does
public sealed class ViewWeapon : Component
{
	private const string TOOL_SETTING = "gmod_toolmode";
	private const float REACH = 8192f;
	private const float LOAD_PAUSE = 1f;
	private const float REPLY_TIME = 0.5f;
	private const int FLAG_ON_GROUND = 1;
	private const string EMPTY = "weapons/clipempty_rifle.wav";
	private const int MOVE_WALK = 2;

	private readonly ViewModelMotion motion = new();
	private ViewModel model;
	private string shown = "";
	private double last_attack;
	private int last_clip;
	private bool is_loading;
	private TimeSince since_loaded;
	private TimeSince since_asked;

	public PlayerControl Player { get; set; }
	public SoundView Sounds { get; set; }
	public ViewModel Model => model;

	// true while lua does not want the weapon to be seen
	public bool IsHidden { get; set; }

	// moves the weapon to where the camera is now and animates what it is doing
	public void Refresh( Vector3 velocity )
	{
		var entity = Player.IsAlive && !Player.IsSeated && !IsHidden && !Player.World.ShowsPlayer ? Player.Weapon : null;
		var name = entity is null ? "" : Player.Client.GetClassName( entity );

		if ( name != shown )
			Show( name, entity );

		if ( !model.IsValid() )
			return;

		Animate( entity, velocity );
		var player = Player.Client.Player;
		var is_on_ground = (player.GetInt( "m_fFlags" ) & FLAG_ON_GROUND) != 0;
		model.Refresh( Scene.Camera, motion, velocity, is_on_ground, player.GetInt( "movetype" ) == MOVE_WALK );
	}

	// returns where the barrel ends, or the camera if there is no weapon to see
	public Transform GetMuzzle()
	{
		return model.IsValid() ? model.GetMuzzleTransform() : Scene.Camera.WorldTransform;
	}

	// changes which weapon is held
	private void Show( string name, Entity entity )
	{
		model?.DestroyGameObject();
		model = null;
		shown = name;

		if ( StandIn.ForWeapon( name ) is not { } stand_in )
			return;

		model = GameObject.Clone( stand_in.ViewPath, new CloneConfig { Parent = GameObject, StartEnabled = true } ).GetComponent<ViewModel>();
		model.OnDeploy();
		last_attack = entity.GetTime( "m_flNextPrimaryAttack" );
		last_clip = WeaponAmmo.GetClip( entity );
		is_loading = false;

		if ( model.GetComponent<PhygunViewmodel>().IsValid() )
			model.AddComponent<PhysgunScreen>();
		else if ( Player.Client.UserInfo.ContainsKey( TOOL_SETTING ) && ToolText.For( Player ) is not null )
			model.AddComponent<Toolgun>();
	}

	// plays the animations for what the weapon just did
	private void Animate( Entity entity, Vector3 velocity )
	{
		var clip = WeaponAmmo.GetClip( entity );
		var reserve = WeaponAmmo.GetReserve( Player.Client.Player, entity );
		model.IsEmpty = clip == 0;
		model.Renderer.Animation.Parameters.TrySet( "b_empty", model.IsEmpty );
		model.Renderer.Animation.Parameters.TrySet( "brake", Player.IsHoldingProp ? 1f : 0f );

		if ( Input.Pressed( "Reload" ) )
			since_asked = 0;

		// the time of the next shot moves on whenever one is fired or a reload starts
		var next_attack = entity.GetTime( "m_flNextPrimaryAttack" );
		var is_busy = next_attack > last_attack;

		if ( is_busy && IsReload( clip, reserve ) )
			StartReload();
		else if ( is_busy && Input.Down( "Attack1" ) )
			Fire();
		else if ( Input.Pressed( "Attack1" ) && clip == 0 && reserve == 0 )
		{
			model.OnDryFire();
			Sounds.PlayOwn( EMPTY );
		}

		last_attack = next_attack;
		AnimateReload( clip );
		RefreshScreens( velocity );
	}

	// shows the weapon being used
	private void Fire()
	{
		is_loading = false;
		model.OnAttack();

		if ( StandIn.ForWeapon( shown ).Shot is { } shot )
			Sounds.PlayOwn( shot );
	}

	// shows a use of the tool gun, which gmod's client also does without waiting for the server
	private void FireTool( Toolgun tool )
	{
		var camera = Scene.Camera.WorldTransform;
		var aim = Scene.Trace.Ray( camera.Position, camera.Position + camera.Forward * REACH ).Run();

		if ( !aim.Hit )
			return;

		model.OnAttack();
		tool.PlayToolEffects( model.GetMuzzleTransform(), new Transform( aim.EndPosition, Rotation.LookAt( aim.Normal ) ) );
	}

	// returns true if a weapon that became busy is reloading, which the server also starts for an empty one
	private bool IsReload( int clip, int reserve )
	{
		return !is_loading && clip >= 0 && clip == last_clip && reserve > 0 && (clip == 0 || since_asked < REPLY_TIME);
	}

	// starts the reload animation
	private void StartReload()
	{
		model.OnReloadStart();
		is_loading = model.IsIncremental;
		since_loaded = 0;
	}

	// follows a reload that is done one shell at a time
	private void AnimateReload( int clip )
	{
		if ( is_loading && clip > last_clip )
		{
			model.OnIncrementalReload();
			since_loaded = 0;
		}

		if ( is_loading && since_loaded > LOAD_PAUSE )
		{
			model.OnReloadFinish();
			is_loading = false;
		}

		last_clip = clip;
	}

	// passes on what the screens and lights of the special weapons show
	private void RefreshScreens( Vector3 velocity )
	{
		if ( model.GetComponent<Toolgun>() is { } tool )
		{
			tool.ToolName = ToolText.For( Player )?.Title ?? "";

			if ( Input.Pressed( "Attack1" ) || Input.Pressed( "Attack2" ) )
				FireTool( tool );
		}

		if ( model.GetComponent<PhysgunScreen>() is not { } screen )
			return;

		var held = Player.HeldProp;
		screen.IsHolding = held is not null;
		screen.IsSpinning = held is not null && Input.Down( "Use" );
		screen.HeldDistance = held is null ? 0 : held.WorldPosition.Distance( Scene.Camera.WorldPosition );
		screen.HeldSpeed = held?.Velocity.Length ?? 0;
		model.GetComponent<PhygunViewmodel>().BeamActive = Player.IsBeamOn;
	}
}
