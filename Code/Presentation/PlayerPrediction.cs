using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

// moves the player at once instead of waiting for the server, then corrects whatever it disagrees with
public sealed class PlayerPrediction
{
	private const int MAX_WAITING = 128;
	private const float TELEPORT = 64;
	private const float MAX_DRIFT = 0.05f;
	private const float CATCH_UP_SPEED = 3f;
	private const float SMOOTH_SECONDS = 0.1f;
	private const float STAIR_SPEED = 160;
	private const int DUCKING_FLAG = 2;
	private const int ON_GROUND_FLAG = 1;
	private const int ROAMING = 6;
	private const int PUSHER = 7;
	private const float MOST_SUNK = 2;
	private const int CLIMBING_FLAG = 8;
	private const int FROZEN_FLAG = 64;

	// how much further than a move what is solid is looked for, so that the next moves find it too
	private const float SEARCH_MARGIN = 64;
	private const string LADDER_TOP = "m_vecPlayerMountPositionTop";
	private const string LADDER_BOTTOM = "m_vecPlayerMountPositionBottom";

	private readonly WorldView world;
	private readonly PlayerMovement movement;
	private readonly List<(UserCommand Command, MoveState Result)> waiting = new();
	private MoveSettings settings = new();

	// what was solid around the player in a frame, and in which box
	private (int Frame, Vector Low, Vector High, List<ConvexShape> Shapes, List<EntityView> Views) around = (-1, default, default, null, null);

	// what the player stands on, and how far it goes in a tick and has gone since the server's last word
	private EntityView carrier;
	private Vector carry;
	private Vector carried;
	private MoveState last;
	private MoveState current;
	private Vector3 error;
	private float eye_height;
	private float stair;
	private int seen_tick = -1;
	private double clock;

	private GameClient Client => world.Client;

	// true while the player moves in a way that can be foreseen
	public bool IsActive { get; private set; }

	public Vector3 Velocity => current.Velocity;
	public Vector3 Origin => current.Origin;
	public bool IsOnGround => current.IsOnGround;

	// how far the server last disagreed about where a command led
	public float Error { get; private set; }

	public PlayerPrediction( WorldView world )
	{
		this.world = world;
		movement = new PlayerMovement( Trace, point => world.Map.Collision.IsWater( point ) ) { Hooks = world.Lua.MoveHooks };
		Client.Commands.OnCommand += Add;
	}

	// stops following the player's commands
	public void Dispose()
	{
		Client.Commands.OnCommand -= Add;
	}

	// takes in the server's latest word on where the player is
	public void Update()
	{
		if ( Client.Entities.Tick == seen_tick )
			return;

		seen_tick = Client.Entities.Tick;
		var was_active = IsActive;
		IsActive = CanPredict();

		if ( !IsActive )
		{
			waiting.Clear();
			return;
		}

		settings = ReadSettings();

		var done = FindProcessed( Client.Player.GetVector( "m_vecOrigin" ) );
		var foreseen = done < 0 ? current : waiting[done].Result;

		var confirmed = ReadState( foreseen );
		Error = done < 0 ? 0 : Vector.Distance( waiting[done].Result.Origin, confirmed.Origin );

		// the one before is kept, as the next answer may include no more than it
		var old = Math.Max( 0, done - 1 );
		waiting.RemoveRange( 0, old );

		var before = current;
		last = current = confirmed;

		// the eyes are still on their way from the step before
		if ( done > old )
			last.Origin += waiting[0].Result.Origin - waiting[1].Result.Origin;

		carrier = world.Find( Client.Player.GetInt( "m_hGroundEntity" ) ) is { } ground && ground.Entity.GetInt( "movetype" ) == PUSHER ? ground : null;
		carry = carrier is null ? Vector.Zero : (Vector)carrier.Velocity * Client.TickInterval;
		carried = carrier is null ? Vector.Zero : -Vector.UnitZ * GetSunk( confirmed.Origin );

		for ( var i = done - old + 1; i < waiting.Count; i++ )
		{
			Move( waiting[i].Command );
			waiting[i] = (waiting[i].Command, current);
		}

		var jump = (Vector3)(before.Origin - current.Origin);
		error = !was_active || jump.Length > TELEPORT ? Vector3.Zero : error + jump;
	}

	// returns which waiting command the server's answer includes last, or -1 if it is not known
	// a packet can be acknowledged a tick before or after its command is run
	private int FindProcessed( Vector origin )
	{
		var acknowledged = waiting.FindIndex( entry => entry.Command.Number == Client.ProcessedCommand );

		if ( acknowledged < 0 )
			return -1;

		return new[] { acknowledged, acknowledged - 1, acknowledged + 1 }
			.Where( index => index >= 0 && index < waiting.Count )
			.MinBy( index => MathF.Round( Vector.Distance( waiting[index].Result.Origin, origin ), 1 ) );
	}

	// returns the time by a clock that goes on by as much as each frame lasts, however late in the frame this is asked
	private double GetTime()
	{
		clock += RealTime.Delta;
		var drift = RealTime.NowDouble - clock;
		return clock += Math.Abs( drift ) > MAX_DRIFT ? drift : drift * Math.Min( 1, RealTime.Delta * CATCH_UP_SPEED );
	}

	// returns where the player's eyes are right now
	public Vector3 GetEyes()
	{
		var fraction = Client.Commands.GetProgress( GetTime(), Client.TickInterval );
		var origin = (Vector3)Vector.Lerp( last.Origin, current.Origin, fraction );
		error = Vector3.Lerp( error, Vector3.Zero, (Time.Delta / SMOOTH_SECONDS).Clamp( 0, 1 ) );
		stair = stair.Approach( 0, STAIR_SPEED * Time.Delta );

		var height = Client.Player.GetVector( current.IsDucked != current.IsDucking ? "m_ViewOffsetDucked" : "m_ViewOffset" ).Z;
		var seconds = current.IsDucked ? settings.StandSeconds : settings.DuckSeconds;

		// in the air the feet move instead of the eyes
		eye_height = current.IsOnGround && eye_height > 0 ? eye_height.Approach( height, settings.EyeHeight * Time.Delta / MathF.Max( 0.01f, seconds ) ) : height;
		return origin + error + Vector3.Up * (eye_height + stair);
	}

	// returns the player's flags with what is foreseen of them
	public int Foresee( int flags )
	{
		flags &= ~(ON_GROUND_FLAG | DUCKING_FLAG);
		return flags | (current.IsOnGround ? ON_GROUND_FLAG : 0) | (current.IsDucked ? DUCKING_FLAG : 0);
	}

	// moves the player for a command that is about to be sent
	private void Add( UserCommand command )
	{
		if ( !IsActive )
			return;

		if ( waiting.Count == MAX_WAITING )
			waiting.RemoveAt( 0 );

		Move( command );
		waiting.Add( (command, current) );

		// a step is climbed in one tick, which the eyes follow more slowly
		var rise = current.Origin.Z - last.Origin.Z;

		if ( last.IsOnGround && current.IsOnGround && last.IsDucked == current.IsDucked && MathF.Abs( rise ) > (MathF.Abs( current.Velocity.X ) + MathF.Abs( current.Velocity.Y )) * Client.TickInterval )
			stair -= rise;
	}

	// moves the player for a command, and then with whatever they stand on
	private void Move( UserCommand command )
	{
		last = current;
		current = movement.Run( current, command, settings, Client.TickInterval );

		if ( current.IsOnGround )
			current.Origin += carry;

		carried += carry;
	}

	// returns how deep the server has the player's feet in what carries them, which a sinking lift does
	private float GetSunk( Vector feet )
	{
		var half = new Vector( PlayerMovement.HALF_WIDTH, PlayerMovement.HALF_WIDTH, 1 );
		var end = feet + Vector.UnitZ;
		var start = end + Vector.UnitZ * MOST_SUNK;
		var trace = new MoveTrace( end );
		carrier.Clip( ref trace, start, end, half, end - half - Vector.One, start + half + Vector.One );
		return trace.IsStuck ? 0 : (1 - trace.Fraction) * MOST_SUNK;
	}

	private bool CanPredict()
	{
		var player = Client.Player;

		return player is not null
			&& (player.GetInt( "m_lifeState" ) == 0 || IsRoaming( player ))
			&& Entity.GetIndex( player.GetInt( "m_hVehicle" ) ) <= 0
			&& (MoveType)player.GetInt( "movetype" ) is var type && (type is MoveType.Walk or MoveType.Noclip || type == MoveType.Ladder && FindLadder( player ) is not null || type == MoveType.Observer && IsRoaming( player ))
			&& (player.GetInt( "m_fFlags" ) & FROZEN_FLAG) == 0
			&& player.GetInt( "moveparent" ) is var parent && Client.Entities.FindHandle( parent ) is null
			&& player.GetFloat( "m_flLaggedMovementValue" ) == 1;
	}

	// returns the ladder the player is on, or null if there is none with two ends
	private Ladder? FindLadder( Entity player )
	{
		if ( Client.Entities.FindHandle( player.GetInt( "m_hLadder" ) ) is not { } ladder || ladder.Class.FindSlot( LADDER_TOP ) < 0 )
			return null;

		var origin = ladder.GetVector( "m_vecOrigin" );
		var found = new Ladder( origin + ladder.GetVector( LADDER_TOP ), origin + ladder.GetVector( LADDER_BOTTOM ) );
		return found.Top == found.Bottom ? null : found;
	}

	// returns true while someone who watches flies around by themselves, which is noclip in all but name
	private bool IsRoaming( Entity player )
	{
		return player.GetInt( "m_iObserverMode" ) == ROAMING && Client.GetSetting( "sv_specnoclip", 1 ) != 0;
	}

	// returns what the server says of the player, filled in with what was foreseen where it says nothing
	private MoveState ReadState( MoveState foreseen )
	{
		var player = Client.Player;
		var flags = player.GetInt( "m_fFlags" );
		var is_climbing = (flags & CLIMBING_FLAG) != 0;
		var is_known = is_climbing && foreseen.ClimbTime > 0;

		return new MoveState
		{
			Type = (MoveType)player.GetInt( "movetype" ),
			Origin = player.GetVector( "m_vecOrigin" ),
			Velocity = new Vector( player.GetFloat( "m_vecVelocity[0]" ), player.GetFloat( "m_vecVelocity[1]" ), player.GetFloat( "m_vecVelocity[2]" ) ),
			IsOnGround = (flags & ON_GROUND_FLAG) != 0,
			IsDucked = (flags & DUCKING_FLAG) != 0,
			IsDucking = player.GetInt( "m_bDucking" ) != 0,
			DuckTime = player.GetFloat( "m_flDucktime" ),
			Grip = 1,
			ClimbTime = is_known ? foreseen.ClimbTime : is_climbing ? PlayerMovement.CLIMB_TIME : 0,
			Climb = is_known ? foreseen.Climb : (Vector)Rotation.FromYaw( player.GetFloat( "m_angEyeAngles[1]" ) ).Forward * PlayerMovement.CLIMB_SPEED,
			Ladder = FindLadder( player ) ?? default,
			Buttons = foreseen.Buttons
		};
	}

	private MoveSettings ReadSettings()
	{
		var player = Client.Player;
		var gravity = player.GetFloat( "m_flGravity" );
		var standard = new MoveSettings();

		return new MoveSettings
		{
			Gravity = Client.GetSetting( "sv_gravity", standard.Gravity ),
			Friction = Client.GetSetting( "sv_friction", standard.Friction ),
			StopSpeed = Client.GetSetting( "sv_stopspeed", standard.StopSpeed ),
			Accelerate = Client.GetSetting( "sv_accelerate", standard.Accelerate ),
			AirAccelerate = Client.GetSetting( "sv_airaccelerate", standard.AirAccelerate ),
			WaterAccelerate = Client.GetSetting( "sv_wateraccelerate", standard.WaterAccelerate ),
			MaxVelocity = Client.GetSetting( "sv_maxvelocity", standard.MaxVelocity ),
			MaxSpeed = Client.GetSetting( "sv_maxspeed", standard.MaxSpeed ),
			NoclipSpeed = Client.GetSetting( "sv_noclipspeed", standard.NoclipSpeed ),
			WalkSpeed = player.GetFloat( "m_fWalkSpeed" ),
			SprintSpeed = player.GetFloat( "m_fSprintSpeed" ),
			SlowWalkSpeed = player.GetFloat( "m_fSlowWalkSpeed" ),
			DuckedSpeed = player.GetFloat( "m_fCrouchedWalkSpeed" ),
			DuckSeconds = player.GetFloat( "m_fDuckSpeed" ),
			StandSeconds = player.GetFloat( "m_fUnDuckSpeed" ),
			LadderSpeed = player.GetFloat( "m_fLadderSpeed" ),
			JumpPower = player.GetFloat( "m_JumpPower" ),
			StepSize = player.GetFloat( "m_StepSize" ),
			GravityScale = gravity == 0 ? 1 : gravity,
			EyeHeight = player.GetVector( "m_ViewOffset" ).Z,
			DuckedEyeHeight = player.GetVector( "m_ViewOffsetDucked" ).Z
		};
	}

	// finds what is solid in a box, unless this frame's last search covers it
	private void LookAround( Vector low, Vector high )
	{
		if ( around.Frame == world.Lua.FrameNumber && Vector.Min( low, around.Low ) == around.Low && Vector.Max( high, around.High ) == around.High )
			return;

		var margin = new Vector( SEARCH_MARGIN );
		(low, high) = (low - margin, high + margin);
		around = (world.Lua.FrameNumber, low, high, world.Map.PropShapes.Find( low, high ), world.FindSolid( low, high ));
	}

	// returns how far a box gets through the map and everything solid on it
	private MoveTrace Trace( Vector start, Vector end, Vector half )
	{
		var trace = new MoveTrace( end );
		var low = Vector.Min( start, end ) - half - Vector.One;
		var high = Vector.Max( start, end ) + half + Vector.One;
		world.Map.Collision.Clip( ref trace, start, end, half );

		LookAround( low, high );

		foreach ( var shape in around.Shapes )
		{
			shape.Clip( ref trace, start, end, half );
		}

		foreach ( var view in around.Views )
		{
			if ( view != carrier && view.BlocksPlayers && world.Lua.MoveHooks.ShouldCollide( view.Entity ) )
				view.Clip( ref trace, start, end, half, low, high );
		}

		// it has gone further than where it was last seen
		if ( carrier is { IsValid: true, BlocksPlayers: true } )
			carrier.Clip( ref trace, start - carried, end - carried, half, low - carried, high - carried );

		return trace;
	}
}
