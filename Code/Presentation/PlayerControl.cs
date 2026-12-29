using System;

// turns input into commands for the server and shows the world through the player's eyes
public sealed class PlayerControl : Component
{
	private const float MOVE_SPEED = 10000f;
	private const float MAX_PITCH = 89f;
	private const float NEAR_PLANE = 1f;
	private const float SOURCE_ASPECT = 4f / 3f;
	private const float PICK_SECONDS = 3f;
	private const float PUNCH_SPEED = 30f;
	private const int MAX_WEAPONS = 256;
	private const byte FLASHLIGHT_IMPULSE = 100;
	private const byte NOCLIP_IMPULSE = 154;
	public const string PHYSGUN = "weapon_physgun";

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
		("Walk", PlayerButtons.Walk),
		("Zoom", PlayerButtons.Zoom)
	};

	// actions that are up to the server, which gamemodes open their menus with
	// what the first function keys do
	private static readonly string[] FUNCTION_ACTIONS = ["ShowHelp", "ShowTeam", "ShowSpare1", "ShowSpare2"];
	private static readonly string[] SERVER_ACTIONS = ["Undo", "ShowHelp", "ShowTeam", "ShowSpare1", "ShowSpare2"];

	// what opens part of the interface, which asks lua itself
	private static readonly string[] MENU_ACTIONS = ["Menu", "ContextMenu", "Chat", "TeamChat", "Score"];

	private PlayerPrediction prediction;
	private Angles look;
	private RealTimeSince since_pick;
	private Vector3 punch;

	public WorldView World { get; set; }
	public ViewWeapon ViewWeapon { get; set; }
	public PhysgunBeam Beam { get; set; }
	public ScreenEffects Effects { get; set; }
	public Captions Captions { get; set; }
	public LuaView Lua { get; set; }

	// where the player looks from, with the horizontal field of view a 4:3 screen would have
	public (Vector3 Position, Angles Angles, float FieldOfView) Eyes { get; private set; }

	// where the cursor points while a menu lets it reach the world, and whether it is pressed there
	public (Vector3 Way, bool IsPressed)? Cursor { get; set; }

	// the weapon in hand, or null
	public Entity Weapon => Client.Entities.FindHandle( Client.Player.GetInt( "m_hActiveWeapon" ) );

	// the weapon highlighted in the weapon menu, or null while it is closed
	public Entity Picked { get; private set; }

	public GameClient Client => World.Client;
	public PlayerPrediction Prediction => prediction;
	public bool IsSeated => Entity.GetIndex( Client.Player.GetInt( "m_hVehicle" ) ) > 0;
	public bool IsWatching => Client.Player.GetInt( "m_iObserverMode" ) != 0;
	public bool IsAlive => Client.Player is { } player && player.GetInt( "m_lifeState" ) == 0;

	// the colour the player chose for their physgun
	public Color BeamColour => Physgun.FindColour( Client.Player );

	// true while the physgun is reaching for or holding something
	public bool IsBeamOn => IsAlive && !IsSeated && Input.Down( "Attack1" ) && Weapon is not null && Client.GetClassName( Weapon ) == PHYSGUN;

	// true while the physgun has hold of something
	public bool IsHoldingProp => IsBeamOn && Entity.GetIndex( Weapon.GetInt( "m_hGrabbedEntity" ) ) > 0;

	// what the physgun has hold of, or null
	public EntityView HeldProp => IsHoldingProp ? World.Find( Weapon.GetInt( "m_hGrabbedEntity" ) ) : null;

	protected override void OnStart()
	{
		prediction = new PlayerPrediction( World );
		Client.OnViewAngles += SetLook;
		Scene.Camera.ZNear = NEAR_PLANE;
		Scene.Camera.FovAxis = CameraComponent.Axis.Vertical;
	}

	protected override void OnDestroy()
	{
		Client.OnViewAngles -= SetLook;
		prediction.Dispose();
	}

	protected override void OnUpdate()
	{
		if ( Client.Player is null )
			return;

		BlockActions();
		ReadWeapon();
		ReadLook();
		ReadMovement();
		ReadCommands();
	}

	protected override void OnPreRender()
	{
		if ( Client.Player is null || World.Find( Client.Player.GetHandle() ) is not { } view )
			return;

		prediction.Update();
		var offset = new Vector3( GetOffset( 0 ), GetOffset( 1 ), GetOffset( 2 ) );
		var origin = view.GetTransform( World.ShownTime ).Position;

		// a driver looks around relative to the seat, which says where their eyes are
		var seat = World.Find( Client.Player.GetInt( "m_hVehicle" ) );
		var facing = seat?.WorldRotation ?? Rotation.Identity;

		var eyes = seat?.GetAttachment( EntityView.DRIVER_EYES )?.Position ?? (prediction.IsActive ? prediction.GetEyes() : origin + offset);
		(eyes, var rotation) = SpectatorCamera.Get( World, eyes, facing * look.ToRotation() );
		Effects.Update();
		eyes += rotation * Effects.Offset;
		rotation *= Rotation.FromRoll( Effects.Roll );
		rotation = (rotation.Angles() + GetPunch()).ToRotation();

		Eyes = Lua.GetView( eyes, rotation.Angles(), GetFieldOfView() );
		Scene.Camera.WorldPosition = Eyes.Position;
		Scene.Camera.WorldRotation = Eyes.Angles.ToRotation();
		Scene.Camera.FieldOfView = 2 * MathF.Atan( MathF.Tan( Eyes.FieldOfView.DegreeToRadian() / 2 ) / SOURCE_ASPECT ).RadianToDegree();
		ViewWeapon.Refresh( prediction.IsActive ? prediction.Velocity : view.Velocity );
		Beam.Refresh();
		Lua.Draw();
	}

	// returns the weapons the player carries, in the order they are picked in
	public List<Entity> GetWeapons()
	{
		return Enumerable.Range( 0, MAX_WEAPONS )
			.Select( i => Client.Entities.FindHandle( Client.Player.GetInt( $"m_hMyWeapons.{i:000}" ) ) )
			.Where( weapon => weapon is { Index: > 0 } )
			.OrderBy( weapon => WeaponApi.GetPlace( Lua.Lua, Lua.Lua.Entities.Find( weapon ) ) )
			.ToList();
	}

	// returns the numbered slot a weapon is picked from
	public int GetSlot( Entity weapon )
	{
		return WeaponApi.GetPlace( Lua.Lua, Lua.Lua.Entities.Find( weapon ) ).Slot;
	}

	// returns the name to show for a weapon
	public string GetTitle( Entity weapon )
	{
		var entity = Lua.Lua.Entities.Find( weapon );
		return WeaponApi.GetTitle( Lua.Lua, entity.ClassName, entity.Table );
	}

	// turns the player to a direction the server or its lua chose
	public void SetLook( float pitch, float yaw )
	{
		look = new Angles( pitch, yaw, 0 );
	}

	// turns the player, or the prop in their physgun while use is held
	private void ReadLook()
	{
		var input = Client.Commands.Input;

		if ( IsHoldingProp && Input.Down( "Use" ) )
		{
			Client.Commands.Input = input with
			{
				MouseX = (short)(input.MouseX + Input.MouseDelta.x),
				MouseY = (short)(input.MouseY + Input.MouseDelta.y)
			};
			return;
		}

		if ( Lua.ApplyMouse( look, Input.MouseDelta ) is { } turned )
			look = turned;
		else
			look += Input.AnalogLook * Lua.GetSensitivity();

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

		if ( Cursor is { IsPressed: true } && !Lua.Lua.RunHook( "PreventScreenClicks" ).IsTrue )
			buttons |= PlayerButtons.Attack;

		Client.Commands.Input = Client.Commands.Input with
		{
			Pitch = look.pitch,
			Yaw = look.yaw,
			Forward = Input.AnalogMove.x * MOVE_SPEED,
			Side = -Input.AnalogMove.y * MOVE_SPEED,
			Buttons = buttons,
			Keys = Lua.Lua.GetHeldKeys(),
			IsTyping = Sandbox.UI.ChatBox.IsTyping,
			Pointing = Cursor?.Way
		};
	}

	// switches to the highlighted weapon on a click, or closes the menu if it was left alone
	private void FinishPick()
	{
		if ( Input.Pressed( "Attack1" ) )
		{
			// the click that picks a weapon must not fire it
			Input.ReleaseAction( "Attack1" );
			Switch( Picked );
			Picked = null;
		}
		else if ( Input.Pressed( "Attack2" ) || since_pick > PICK_SECONDS )
		{
			Input.ReleaseAction( "Attack2" );
			Picked = null;
		}
	}

	// highlights weapons with the number keys and wheel, which moves props while the physgun holds one
	private void ReadWeapon()
	{
		if ( Picked is not null )
			FinishPick();

		var wheel = Math.Sign( Input.MouseWheel.y );

		if ( IsHoldingProp )
		{
			Client.Commands.Input = Client.Commands.Input with { Wheel = (sbyte)(Client.Commands.Input.Wheel + wheel) };
			return;
		}

		for ( var i = 0; i < WeaponApi.SLOTS; i++ )
		{
			if ( Input.Pressed( $"Slot{i + 1}" ) )
				PickNext( GetWeapons().Where( weapon => GetSlot( weapon ) == i ).ToList(), 1 );
		}

		if ( wheel > 0 && !Lua.Blocks( "SlotPrev" ) || Input.Pressed( "SlotPrev" ) )
			PickNext( GetWeapons(), -1 );
		else if ( wheel < 0 && !Lua.Blocks( "SlotNext" ) || Input.Pressed( "SlotNext" ) )
			PickNext( GetWeapons(), 1 );
	}

	// switches to a carried weapon by its class
	public void SwitchTo( string class_name )
	{
		if ( GetWeapons().Find( weapon => Client.GetClassName( weapon ) == class_name ) is { } weapon )
			Switch( weapon );
	}

	// highlights the weapon after the current one, or the first if it is not in the list
	private void PickNext( List<Entity> weapons, int direction )
	{
		if ( weapons.Count == 0 )
			return;

		var current = weapons.IndexOf( Picked ?? Weapon );
		var next = current < 0 ? 0 : (current + direction + weapons.Count) % weapons.Count;
		since_pick = 0;

		if ( PlayerSettings.IsOn( PlayerSettings.SWITCHES_FAST ) )
			Switch( weapons[next] );
		else
			Picked = weapons[next];
	}

	// does what gmod binds to keys
	private void ReadCommands()
	{
		if ( Input.Pressed( "Flashlight" ) )
			Client.Commands.Input = Client.Commands.Input with { Impulse = FLASHLIGHT_IMPULSE };

		if ( Input.Pressed( "Noclip" ) )
			ToggleNoclip();

		for ( var i = 0; i < FUNCTION_ACTIONS.Length; i++ )
		{
			if ( FunctionKeys.IsPressed( i + 1 ) )
				Press( FUNCTION_ACTIONS[i] );
		}

		foreach ( var action in SERVER_ACTIONS.Where( Input.Pressed ) )
		{
			Client.SendCommand( PlayerScreen.FindCommand( action ) );
		}
	}

	// asks the server to let the player fly or walk again, which scripts here hear of too
	private void ToggleNoclip()
	{
		Lua.Lua.RunHook( "PlayerNoClip", Lua.Lua.LocalPlayer, Client.Player.GetInt( "movetype" ) != (int)MoveType.Noclip );
		Client.Commands.Input = Client.Commands.Input with { Impulse = NOCLIP_IMPULSE };
	}

	// asks the server for another weapon
	private void Switch( Entity weapon )
	{
		var entities = Lua.Lua.Entities;
		Lua.Lua.RunHook( "PlayerSwitchWeapon", Lua.Lua.LocalPlayer, Weapon is null ? entities.Null : entities.Find( Weapon ), entities.Find( weapon ) );
		Client.Commands.Input = Client.Commands.Input with { Weapon = weapon.Index };
	}

	// does what a key that is up to the server does, unless lua blocks it
	public void Press( string action )
	{
		if ( Client.Player is not null && !Lua.Blocks( action ) )
			Client.SendCommand( PlayerScreen.FindCommand( action ) );
	}

	// presses one of the first function keys, for scripts that watch the key as well as for the server
	public void PressFunction( int number )
	{
		FunctionKeys.Tap( number );
		Press( FUNCTION_ACTIONS[number - 1] );
	}

	// s&box keeps the function keys, so players bind them to these in its console
	[ConCmd( "gm_showhelp" )]
	public static void ShowHelp() => ServerSession.Player?.PressFunction( 1 );

	[ConCmd( "gm_showteam" )]
	public static void ShowTeam() => ServerSession.Player?.PressFunction( 2 );

	[ConCmd( "gm_showspare1" )]
	public static void ShowSpare1() => ServerSession.Player?.PressFunction( 3 );

	[ConCmd( "gm_showspare2" )]
	public static void ShowSpare2() => ServerSession.Player?.PressFunction( 4 );

	// returns one axis of how far the eyes are from the player's feet
	private float GetOffset( int axis )
	{
		return Client.Player.GetFloat( $"m_vecViewOffset[{axis}]" );
	}

	// returns the field of view the server or lua wants, which is the horizontal one of a 4:3 screen
	private float GetFieldOfView()
	{
		var player = Lua.Lua.LocalPlayer;
		var wanted = OrUsual( EntityApi.GetNumber( player, "m_iFOV", false ) );
		var seconds = EntityApi.GetNumber( player, "m_flFOVRate", false );

		if ( seconds <= 0 )
			return wanted;

		var start = player.Numbers.TryGetValue( "m_flFOVTime", out var changed ) ? changed : Client.Player.GetTime( "m_flFOVTime" );
		var share = (World.Now - start) / seconds;
		return share >= 1 ? wanted : MathX.Lerp( OrUsual( EntityApi.GetNumber( player, "m_iFOVStart", false ) ), wanted, (float)share );
	}

	// returns a field of view, where 0 stands for the usual one
	private static float OrUsual( double field )
	{
		return field > 0 ? (float)field : PlayerSettings.FieldOfView;
	}

	// returns how far recoil turns the view, which the server only says once a tick
	private Angles GetPunch()
	{
		var wanted = Client.Player.GetVector( "m_vecPunchAngle" );
		punch = Vector3.Lerp( punch, wanted, (Time.Delta * PUNCH_SPEED).Clamp( 0, 1 ) );
		return new Angles( punch.x, punch.y, punch.z );
	}

	// lets go of what lua does not let the player press
	private void BlockActions()
	{
		FunctionKeys.ReleaseNumbers();

		foreach ( var action in Input.ActionNames.Where( Input.Pressed ).Where( action => !MENU_ACTIONS.Contains( action ) && Lua.Blocks( action ) ).ToList() )
		{
			Input.ReleaseAction( action );
		}
	}
}
