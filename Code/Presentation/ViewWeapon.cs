// shows the weapon in the hands of the player, or of whoever they see through the eyes of, with sandbox mode's view models, playing what the server says it does
public sealed class ViewWeapon : Component
{
	private const string TOOL_GUN = "gmod_tool";
	private const string TOOL_SETTING = "gmod_toolmode";
	private const float LOAD_PAUSE = 1f;
	private const int FLAG_ON_GROUND = 1;
	private const int UNDER_WATER = 3;
	private const int PRIMARY_ATTACK = 181;
	private const int DOUBLE_PELLETS = 12;
	private const int MOVE_WALK = 2;
	private const string MUZZLE = "muzzle";

	// parts of the names of activities that look like an attack
	private static readonly string[] ATTACKS = ["ATTACK", "FIRE", "SHOOT", "HIT", "MISS", "THROW", "RECOIL"];

	// what gmod's own weapons hit with
	private static readonly Dictionary<string, Shot> HITS = new()
	{
		["weapon_pistol"] = new( 1, 0.03f, 0.03f ) { TracerEvery = 2 },
		["weapon_alyxgun"] = new( 1, 0.02618f, 0.02618f ) { TracerEvery = 2 },
		["weapon_357"] = new( 1, 0, 0 ) { TracerEvery = 4 },
		["weapon_smg1"] = new( 1, 0.04362f, 0.04362f ) { TracerEvery = 2 },
		[EnergyLook.GUN] = new( 1, 0.02618f, 0.02618f ) { TracerEvery = 2 },
		["weapon_shotgun"] = new( 7, 0.08716f, 0.08716f ) { TracerEvery = 4 },
		["weapon_crowbar"] = new( 1, 0, 0 ) { IsMelee = true },
		["weapon_stunstick"] = new( 1, 0, 0 ) { IsMelee = true }
	};

	private readonly ViewModelMotion motion = new();
	private readonly WeaponWatch watch = new();
	private ViewModel model;
	private RealViewModel real;
	private (string Name, string Model) shown = ("", "");
	private bool is_item;
	private bool is_drawn_by_lua = true;
	private bool has_arms;
	private (Color Colour, Material Material) surface;
	private int last_restarts;
	private bool is_loading;
	private TimeSince since_loaded;

	public PlayerControl Player { get; set; }
	public ActionView Actions { get; set; }

	private ClientLua Lua => Player.World.Lua;
	private EntityView Watched => Player.World.Watched is { IsPlayer: true } watched ? watched : null;
	public ViewModel Model => model;

	// the server's own model, if that is what is seen
	public RealViewModel Real => real;

	// true while there is a weapon in view for lua to draw on
	public bool IsVisible => model.IsValid() || real is not null;

	// true while lua does not want the weapon to be seen
	public bool IsHidden { get; set; }

	// moves the weapon to where the camera is now and animates what it is doing
	public void Refresh( Vector3 velocity )
	{
		var entity = IsHidden || Player.World.ShowsPlayer ? null : FindWeapon();
		var name = entity is null ? "" : Player.Client.GetClassName( entity );
		var path = entity is null ? "" : Lua.GetModel( SequenceApi.GetViewModel( Lua ) );
		var found = path.Length > 0 ? Player.World.Content.Models.Find( path ) : null;

		// what cannot move is not even held, as its arms are only in place while it is animated
		if ( found is { Sequences.Count: 0 } )
			found = null;

		if ( (name, path) != shown || found != real?.Model )
			Show( name, path, found, entity );

		var player = Watched?.Entity ?? Player.Client.Player;
		velocity = Watched?.Velocity ?? velocity;
		var is_on_ground = (player.GetInt( "m_fFlags" ) & FLAG_ON_GROUND) != 0;
		real?.Refresh( Scene.Camera, motion, velocity, is_on_ground, Player.Eyes.FieldOfView );

		if ( entity is not null && !is_item && !IsScripted( name ) && Watched is null )
			FollowGun( entity );

		if ( !model.IsValid() )
			return;

		if ( !is_item && IsScripted( name ) )
			AnimateScripted( Lua.Entities.Find( entity ) );

		RefreshScreens();

		model.Refresh( Scene.Camera, motion, velocity, is_on_ground, player.GetInt( "movetype" ) == MOVE_WALK );
	}

	// plays what the player whose eyes are looked through did
	public void ShowGesture( PlayerGesture gesture )
	{
		if ( !model.IsValid() || is_item )
			return;

		if ( gesture is PlayerGesture.AttackPrimary or PlayerGesture.AttackSecondary )
			model.OnAttack();
		else if ( gesture == PlayerGesture.Reload )
			model.OnReloadStart();
	}

	// returns what the player seen through the eyes of has in their hands, or null
	private Entity FindWeapon()
	{
		if ( Watched is { } watched )
			return watched.Entity.GetInt( "m_lifeState" ) == 0 ? Player.Client.Entities.FindHandle( watched.Entity.GetInt( "m_hActiveWeapon" ) ) : null;

		return Player.IsAlive && !Player.IsWatching && !Player.IsSeated ? Player.Weapon : null;
	}

	// takes the weapon and the arms out of view until lua draws them
	public void ResetLua()
	{
		is_drawn_by_lua = false;
		has_arms = false;
	}

	// draws the weapon in lua's own look
	public void DrawByLua( Color colour, Material material )
	{
		is_drawn_by_lua = true;
		real?.SetSurface( colour, material );

		if ( !model.IsValid() || surface == (colour, material) )
			return;

		surface = (colour, material);
		model.Renderer.Tint = colour;
		model.Renderer.MaterialOverride = material;
	}

	// draws the arms that hold the weapon
	public void DrawArms()
	{
		has_arms = true;
	}

	// takes in what lua drew, once it is done with the frame
	public void FinishLua()
	{
		real?.Show( is_drawn_by_lua, has_arms );

		if ( !model.IsValid() )
			return;

		foreach ( var renderer in model.GetComponentsInChildren<ModelRenderer>( true ) )
		{
			renderer.SceneObject?.RenderingEnabled = is_drawn_by_lua;
		}
	}

	// returns where the barrel ends, or the camera if there is no weapon to see
	public Transform GetMuzzle()
	{
		if ( real is not null )
			return real.GetAttachment( MUZZLE ) ?? real.GetAttachment( "1" ) ?? Scene.Camera.WorldTransform;

		return model.IsValid() ? model.GetMuzzleTransform() : Scene.Camera.WorldTransform;
	}

	// changes which weapon is held
	private void Show( string name, string path, ContentModel found, Entity entity )
	{
		model?.DestroyGameObject();
		model = null;
		real?.Delete();
		real = null;
		shown = (name, path);
		surface = (Color.White, null);

		if ( entity is not null )
			watch.Start( ReadState( entity ) );

		is_loading = false;

		if ( found is not null )
		{
			real = new RealViewModel( GameObject, found, Player.World.Images, Lua.Entities.Find( entity ) );
			return;
		}

		// scripts without a view model want nothing to be seen, and one that is here only needs to be read
		if ( IsScripted( name ) && (path.Length == 0 || Player.World.Content.Files.Contains( path )) || Player.World.Content.Models.IsLoading( path ) )
			return;

		var stand_in = StandIn.ForWeapon( name, path );
		var world_model = entity is null ? "" : Player.Client.GetWorldModelName( entity );
		is_item = stand_in is null && HeldItem.IsItem( path, world_model );

		if ( stand_in is null && !is_item )
			return;

		last_restarts = Lua.Entities.Find( entity ).Restarts;

		model = GameObject.Clone( (stand_in ?? HeldItem.Hands).ViewPath, new CloneConfig { Parent = GameObject, StartEnabled = true } ).GetComponent<ViewModel>();
		model.OnDeploy();

		if ( is_item )
			HeldItem.Replace( model, world_model );
		else if ( name == EnergyLook.GUN )
			EnergyLook.Apply( model );

		if ( model.GetComponent<PhygunViewmodel>().IsValid() )
			model.AddComponent<PhysgunScreen>();
		else if ( name == TOOL_GUN )
			model.AddComponent<Toolgun>();
	}

	// plays what a script told its weapon to
	private void AnimateScripted( LuaEntity weapon )
	{
		if ( weapon.Restarts == last_restarts )
			return;

		last_restarts = weapon.Restarts;
		var activity = SequenceApi.FindActivityName( Lua, (int)EntityApi.GetNumber( weapon, "activity" ) ) ?? "";

		if ( activity.Contains( "DRYFIRE" ) )
			model.OnDryFire();
		else if ( activity.Contains( "RELOAD" ) )
			model.OnReloadStart();
		else if ( activity.Contains( "DRAW" ) || activity.Contains( "DEPLOY" ) )
			model.OnDeploy();
		else if ( ATTACKS.Any( activity.Contains ) )
			model.OnAttack();
	}

	// returns true if a class is of a weapon that scripts make work
	private bool IsScripted( string name )
	{
		return name.Length > 0 && !Lua.StockWeapons.ContainsKey( name );
	}

	// shows and plays what a gun of gmod's own does, whose model only needs to be told if it is a stand-in
	private void FollowGun( Entity entity )
	{
		var state = ReadState( entity );
		var player = Player.Client.Player;
		var keys = new WeaponKeys( Input.Down( "Attack1" ), Input.Pressed( "Attack1" ), Input.Down( "Attack2" ), Input.Pressed( "Reload" ) );
		var server_time = player.GetInt( "m_nTickBase" ) * (double)Player.Client.TickInterval;

		foreach ( var act in watch.Follow( state, keys, RealTime.Now, server_time, player.GetInt( "m_nWaterLevel" ) < UNDER_WATER ) )
		{
			if ( Lua.WeaponSounds.GetValueOrDefault( shown.Name )?.GetValueOrDefault( act ) is { } sound )
				Lua.Sounds.Play( new SoundRequest( sound ) { Source = Lua.LocalPlayer } );

			if ( act is WeaponAct.Shot or WeaponAct.Double && HITS.TryGetValue( shown.Name, out var shot ) )
				Actions.ShowOwnShot( act == WeaponAct.Double && state.NeedsPump ? shot with { Count = DOUBLE_PELLETS } : shot );

			if ( real is not null && watch.IsForeseen )
				SequenceApi.PlayActivity( Lua, SequenceApi.GetViewModel( Lua ), PRIMARY_ATTACK );

			if ( model.IsValid() )
				Animate( act );
		}

		if ( model.IsValid() )
			AnimateClip( state.Clip );
	}

	private WeaponState ReadState( Entity entity )
	{
		var player = Player.Client.Player;
		return new WeaponState( WeaponAmmo.GetClip( entity ), WeaponAmmo.GetReserve( player, entity ), WeaponAmmo.GetSecondary( player, entity ),
			entity.GetTime( "m_flNextPrimaryAttack" ), entity.GetTime( "m_flNextSecondaryAttack" ), entity.GetInt( "m_bNeedPump" ) != 0, WeaponAmmo.UsesAmmo( entity ) );
	}

	// plays a stand-in's animation for what the gun did
	private void Animate( WeaponAct act )
	{
		if ( act is WeaponAct.Shot or WeaponAct.Double )
		{
			is_loading = false;
			model.OnAttack();
		}
		else if ( act == WeaponAct.Dry )
		{
			model.OnDryFire();
		}
		else if ( act == WeaponAct.Reload )
		{
			model.OnReloadStart();
			is_loading = model.IsIncremental;
			since_loaded = 0;
		}
		else if ( act == WeaponAct.Load && is_loading )
		{
			model.OnIncrementalReload();
			since_loaded = 0;
		}
	}

	// shows if a stand-in is loaded and holds a prop, and ends a reload that is done one shell at a time
	private void AnimateClip( int clip )
	{
		model.IsEmpty = clip == 0;
		model.Renderer.Animation.Parameters.TrySet( "b_empty", model.IsEmpty );
		model.Renderer.Animation.Parameters.TrySet( "brake", Player.IsHoldingProp ? 1f : 0f );

		if ( !is_loading || since_loaded <= LOAD_PAUSE )
			return;

		model.OnReloadFinish();
		is_loading = false;
	}

	// passes on what the screens and lights of the special weapons show
	private void RefreshScreens()
	{
		if ( model.GetComponent<Toolgun>() is { } tool )
		{
			tool.ToolName = Lua.ReadText( $"#tool.{Player.Client.UserInfo.GetValueOrDefault( TOOL_SETTING )}.name" );

			if ( Input.Pressed( "Attack1" ) || Input.Pressed( "Attack2" ) )
				tool.SpinCoil();
		}

		if ( model.GetComponent<PhysgunScreen>() is not { } screen )
			return;

		var held = Player.HeldProp;
		screen.IsHolding = held is not null;
		screen.IsSpinning = held is not null && Input.Down( "Use" );
		screen.HeldDistance = held is null ? 0 : held.WorldPosition.Distance( Scene.Camera.WorldPosition );
		screen.HeldSpeed = held?.Velocity.Length ?? 0;
		screen.BeamColour = Player.BeamColour;

		var glow = model.GetComponent<PhygunViewmodel>();
		glow.BeamActive = Player.IsBeamOn;
		glow.BeamColour = Player.BeamColour;
	}
}
