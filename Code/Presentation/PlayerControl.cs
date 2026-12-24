using System;

// turns input into commands for the server and shows the world through the player's eyes
public sealed class PlayerControl : Component
{
	private const float MOVE_SPEED = 10000f;
	private const float MAX_PITCH = 89f;
	private const float NEAR_PLANE = 1f;
	private const float DEFAULT_FOV = 75f;
	private const float SOURCE_ASPECT = 4f / 3f;
	private const float SWITCH_SECONDS = 0.5f;
	private const int MAX_WEAPONS = 256;
	private const byte FLASHLIGHT_IMPULSE = 100;
	private const string PHYSGUN = "weapon_physgun";

	private static readonly (string Action, PlayerButtons Button)[] BUTTONS =
	{
		("Attack1", PlayerButtons.Attack),
		("Attack2", PlayerButtons.Attack2),
		("Jump", PlayerButtons.Jump),
		("Duck", PlayerButtons.Duck),
		("Forward", PlayerButtons.Forward),
		("Backward", PlayerButtons.Back),
		("Left", PlayerButtons.MoveLeft),
		("Right", PlayerButtons.MoveRight),
		("Use", PlayerButtons.Use),
		("Reload", PlayerButtons.Reload),
		("Run", PlayerButtons.Speed),
		("Walk", PlayerButtons.Walk)
	};

	private readonly Dictionary<string, int> slots = new();
	private Angles look;

	public WorldView World { get; set; }
	public ViewWeapon ViewWeapon { get; set; }
	public PhysgunBeam Beam { get; set; }

	// seconds since the player last picked a weapon
	public RealTimeSince SinceSwitch { get; private set; } = float.MaxValue;

	// the weapon being switched to, or the one in hand
	public Entity Weapon { get; private set; }

	public GameClient Client => World.Client;
	public bool IsAlive => Client.Player is { } player && player.GetInt( "m_lifeState" ) == 0;

	private bool HoldsProp => Weapon is not null && Entity.GetIndex( Weapon.GetInt( "m_hGrabbedEntity" ) ) > 0 && Client.GetClassName( Weapon ) == PHYSGUN;

	protected override void OnStart()
	{
		Client.OnViewAngles += SetLook;
		Scene.Camera.ZNear = NEAR_PLANE;
		Scene.Camera.FovAxis = CameraComponent.Axis.Vertical;
	}

	protected override void OnDestroy()
	{
		Client.OnViewAngles -= SetLook;
	}

	protected override void OnUpdate()
	{
		if ( Client.Player is null )
			return;

		ReadWeapon();
		ReadLook();
		ReadMovement();
		ReadCommands();
	}

	protected override void OnPreRender()
	{
		if ( Client.Player is null || World.Find( Client.Player.GetHandle() ) is not { } view )
			return;

		var time = World.ShownTime + 2 * Client.TickInterval;
		var offset = new Vector3( GetOffset( 0 ), GetOffset( 1 ), GetOffset( 2 ) );
		var origin = view.GetTransform( time ).Position;

		// a driver looks around relative to the seat
		var seat = World.Find( Client.Player.GetInt( "m_hVehicle" ) );
		var facing = seat?.GetTransform( time ).Rotation ?? Rotation.Identity;

		Scene.Camera.WorldPosition = origin + offset;
		Scene.Camera.WorldRotation = facing * look.ToRotation();
		Scene.Camera.FieldOfView = GetFieldOfView();
		ViewWeapon.Refresh( view.Velocity.Length );
		Beam.Refresh();
	}

	// returns the weapons the player carries, in the order they are picked in
	public List<Entity> GetWeapons()
	{
		return Enumerable.Range( 0, MAX_WEAPONS )
			.Select( i => Client.Entities.FindHandle( Client.Player.GetInt( $"m_hMyWeapons.{i:000}" ) ) )
			.Where( weapon => weapon is { Index: > 0 } )
			.OrderBy( GetSlot )
			.ToList();
	}

	// returns the numbered slot a weapon is picked from
	public int GetSlot( Entity weapon )
	{
		var name = Client.GetClassName( weapon );

		if ( !slots.TryGetValue( name, out var slot ) )
			slots[name] = slot = WeaponSlots.Find( name, Client.Lua );

		return slot;
	}

	// turns the player to a direction the server chose
	private void SetLook( float pitch, float yaw )
	{
		look = new Angles( pitch, yaw, 0 );
	}

	// turns the player, or the prop in their physgun while use is held
	private void ReadLook()
	{
		var input = Client.Commands.Input;

		if ( HoldsProp && Input.Down( "Use" ) && Input.Down( "Attack1" ) )
		{
			Client.Commands.Input = input with
			{
				MouseX = (short)(input.MouseX + Input.MouseDelta.x),
				MouseY = (short)(input.MouseY + Input.MouseDelta.y)
			};
			return;
		}

		look += Input.AnalogLook;
		look.pitch = look.pitch.Clamp( -MAX_PITCH, MAX_PITCH );
		look.yaw = look.yaw.NormalizeDegrees();
		look.roll = 0;
	}

	// passes on movement and held buttons
	private void ReadMovement()
	{
		var buttons = default( PlayerButtons );

		foreach ( var (action, button) in BUTTONS )
		{
			if ( Input.Down( action ) )
				buttons |= button;
		}

		Client.Commands.Input = Client.Commands.Input with
		{
			Pitch = look.pitch,
			Yaw = look.yaw,
			Forward = Input.AnalogMove.x * MOVE_SPEED,
			Side = -Input.AnalogMove.y * MOVE_SPEED,
			Buttons = buttons
		};
	}

	// switches weapon with the number keys and wheel, which moves props while the physgun holds one
	private void ReadWeapon()
	{
		if ( SinceSwitch > SWITCH_SECONDS || Weapon is null )
			Weapon = Client.Entities.FindHandle( Client.Player.GetInt( "m_hActiveWeapon" ) );

		var wheel = Math.Sign( Input.MouseWheel.y );

		if ( HoldsProp && Input.Down( "Attack1" ) )
		{
			Client.Commands.Input = Client.Commands.Input with { Wheel = (sbyte)(Client.Commands.Input.Wheel + wheel) };
			return;
		}

		for ( var i = 0; i < WeaponSlots.COUNT; i++ )
		{
			if ( Input.Pressed( $"Slot{i + 1}" ) )
				PickNext( GetWeapons().Where( weapon => GetSlot( weapon ) == i ).ToList(), 1 );
		}

		if ( wheel != 0 )
			PickNext( GetWeapons(), -wheel );
	}

	// switches to a carried weapon by its class
	public void PickWeapon( string class_name )
	{
		PickNext( GetWeapons().Where( weapon => Client.GetClassName( weapon ) == class_name ).ToList(), 1 );
	}

	// switches to the weapon after the current one, or to the first if it is not in the list
	private void PickNext( List<Entity> weapons, int direction )
	{
		if ( weapons.Count == 0 )
			return;

		var current = weapons.IndexOf( Weapon );
		var next = current < 0 ? 0 : (current + direction + weapons.Count) % weapons.Count;
		Weapon = weapons[next];
		SinceSwitch = 0;
		Client.Commands.Input = Client.Commands.Input with { Weapon = Weapon.Index };
	}

	// runs the commands gmod binds to keys
	private void ReadCommands()
	{
		if ( Input.Pressed( "Flashlight" ) )
			Client.Commands.Input = Client.Commands.Input with { Impulse = FLASHLIGHT_IMPULSE };

		if ( Input.Pressed( "Noclip" ) )
			Client.SendCommand( "noclip" );

		if ( Input.Pressed( "Undo" ) )
			Client.SendCommand( "undo" );
	}

	// returns one axis of how far the eyes are from the player's feet
	private float GetOffset( int axis )
	{
		return Client.Player.GetFloat( $"m_vecViewOffset[{axis}]" );
	}

	// returns the vertical field of view, which gmod gives as the horizontal one of a 4:3 screen
	private float GetFieldOfView()
	{
		var wanted = Client.Player.GetFloat( "m_iFOV" );
		var horizontal = wanted > 0 ? wanted : DEFAULT_FOV;
		return 2 * MathF.Atan( MathF.Tan( horizontal.DegreeToRadian() / 2 ) / SOURCE_ASPECT ).RadianToDegree();
	}
}
