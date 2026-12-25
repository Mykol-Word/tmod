using System;
using Vector = System.Numerics.Vector3;

// moves a player for one command the way source servers do
public sealed class PlayerMovement
{
	public const float STAND_HEIGHT = 72;
	public const float DUCK_HEIGHT = 36;
	public const float HALF_WIDTH = 16;
	private const float WALKABLE = 0.7f;
	private const float GROUND_REACH = 2;
	private const float LEAVES_GROUND = 140;
	private const float GAP = 0.03125f;
	private const float AIR_SPEED = 30;
	private const float RISING_GRIP = 0.25f;
	private const float SINK_SPEED = 60;
	private const float WATER_SLOWDOWN = 0.8f;
	private const float SWIM_UP = 100;
	public const float CLIMB_TIME = 2000;
	public const float CLIMB_SPEED = 50;
	private const float CLIMB_UP = 256;
	private const float CLIMB_REACH = 24;
	private const float CLIMB_ROOM = 8;
	private const float CLIMB_DROP = 1024;
	private const float FALLS_IN = -180;
	private const float DUCK_TIMER = 1000;
	private const float NOCLIP_UNIT = 100;
	private const float NOCLIP_FAST = 3;
	private const float NOCLIP_SLOW = 0.1f;
	private const float LADDER_REACH = 6;
	private const float LADDER_JUMP = 200;
	private const float LADDER_JUMP_UP = 50;
	private const float LEVEL_LADDER = 64;
	private const float LADDER_TURN = 0.3f;
	private const int MAX_BUMPS = 4;
	private const int MAX_PLANES = 5;

	// traces a box from its middle, given half its size
	public delegate MoveTrace Tracer( Vector start, Vector end, Vector half );

	private readonly Tracer tracer;
	private readonly Func<Vector, bool> is_water;

	private MoveSettings settings;
	private MoveState state;
	private Vector velocity;
	private Vector origin;
	private Vector forward;
	private Vector right;
	private float forward_move;
	private float side_move;
	private float max_speed;
	private float seconds;

	// what scripts do with each step, or null if there are none
	public IMoveHooks Hooks { get; set; }

	private float Height => state.IsDucked ? DUCK_HEIGHT : STAND_HEIGHT;

	public PlayerMovement( Tracer tracer, Func<Vector, bool> is_water )
	{
		this.tracer = tracer;
		this.is_water = is_water;
	}

	// returns where a command takes a player
	public MoveState Run( MoveState from, UserCommand command, MoveSettings settings, float seconds )
	{
		this.settings = settings;
		this.seconds = seconds;
		state = from;

		var angles = new Vector( command.Pitch, command.Yaw, 0 );
		var move = new MoveData
		{
			Buttons = command.Buttons,
			OldButtons = from.Buttons,
			Forward = command.Forward,
			Side = command.Side,
			Up = command.Up,
			Angles = angles,
			MoveAngles = angles,
			MaxSpeed = settings.WalkSpeed,
			MaxClientSpeed = GetMaxSpeed( command.Buttons ),
			Origin = from.Origin,
			Velocity = from.Velocity
		};
		var speed = move.MaxClientSpeed * GetCrouch();
		Hooks?.Setup( move, command );
		move.MaxSpeed = speed;

		if ( Hooks?.Move( move ) != true )
			Step( move );

		if ( Hooks?.Finish( move ) != true )
		{
			state.Origin = move.Origin;
			state.Velocity = move.Velocity;
		}

		state.Buttons = move.Buttons;
		return state;
	}

	// moves the player and notes where they got to
	private void Step( MoveData move )
	{
		origin = move.Origin;
		velocity = move.Velocity;
		forward_move = move.Forward;
		side_move = move.Side;
		Face( move.MoveAngles.X, move.MoveAngles.Y );

		if ( move.MaxClientSpeed != 0 )
			move.MaxSpeed = MathF.Min( move.MaxSpeed, move.MaxClientSpeed );

		var holds_duck = move.Buttons.HasFlag( PlayerButtons.Duck );
		var held_duck = move.OldButtons.HasFlag( PlayerButtons.Duck );
		var jumps = move.Buttons.HasFlag( PlayerButtons.Jump ) && !move.OldButtons.HasFlag( PlayerButtons.Jump );
		var fall = state.IsOnGround ? 0 : -velocity.Z;

		if ( state.Type is MoveType.Noclip or MoveType.Observer )
		{
			state.DuckTime = MathF.Max( 0, state.DuckTime - seconds * 1000 );
			FindGround();
			Duck( holds_duck, held_duck );
			Fly( move.Buttons );
		}
		else if ( state.Type is MoveType.Walk or MoveType.Ladder )
		{
			max_speed = move.MaxSpeed / GetCrouch();
			LimitInput();
			state.DuckTime = MathF.Max( 0, state.DuckTime - seconds * 1000 );
			FindGround();
			Duck( holds_duck, held_duck );

			if ( state.Type == MoveType.Ladder && HoldLadder( move.Buttons ) )
				ClimbLadder();
			else
				Walk( move.Buttons.HasFlag( PlayerButtons.Jump ), jumps );

			if ( state.IsOnGround && fall > 0 )
				Hooks?.Land( fall, state.WaterLevel > 0 );
		}

		move.Origin = origin;
		move.Velocity = velocity;
		move.Forward = forward_move;
		move.Side = side_move;
		move.OldButtons = move.Buttons;
	}

	// returns the share of their speed the player has left by crouching
	private float GetCrouch()
	{
		return state.IsDucked && state.IsOnGround && settings.DuckedSpeed > 0 ? settings.DuckedSpeed : 1;
	}

	// turns the player's angles into directions
	private void Face( float pitch, float yaw )
	{
		var (sin_pitch, cos_pitch) = MathF.SinCos( pitch * MathF.PI / 180 );
		var (sin_yaw, cos_yaw) = MathF.SinCos( yaw * MathF.PI / 180 );
		forward = new Vector( cos_pitch * cos_yaw, cos_pitch * sin_yaw, -sin_pitch );
		right = new Vector( sin_yaw, -cos_yaw, 0 );
	}

	private float GetMaxSpeed( PlayerButtons buttons )
	{
		var speed = settings.WalkSpeed;

		if ( buttons.HasFlag( PlayerButtons.Speed ) && !state.IsDucked )
			speed = settings.SprintSpeed;
		else if ( buttons.HasFlag( PlayerButtons.Walk ) )
			speed = settings.SlowWalkSpeed;

		return MathF.Min( speed, settings.MaxSpeed );
	}

	// keeps diagonal movement from being faster
	private void LimitInput()
	{
		var speed = MathF.Sqrt( forward_move * forward_move + side_move * side_move );

		if ( speed <= max_speed || speed == 0 )
			return;

		forward_move *= max_speed / speed;
		side_move *= max_speed / speed;
	}

	private void Walk( bool holds_jump, bool jumps )
	{
		FindWater();

		if ( state.WaterLevel < 2 )
			Fall();

		if ( state.ClimbTime > 0 )
		{
			ClimbOut();
			return;
		}

		if ( state.WaterLevel >= 2 )
		{
			if ( state.WaterLevel == 2 )
				TryClimbOut();

			if ( velocity.Z < 0 )
				state.ClimbTime = 0;

			if ( holds_jump && state.ClimbTime == 0 )
			{
				state.IsOnGround = false;
				velocity.Z = SWIM_UP;
			}

			Swim( holds_jump );
			FindGround();

			if ( state.IsOnGround )
				velocity.Z = 0;

			return;
		}

		if ( jumps )
			Jump();

		if ( state.IsOnGround )
		{
			velocity.Z = 0;
			SlowDown();
		}

		LimitVelocity();

		if ( state.IsOnGround )
			MoveOnGround();
		else
			MoveInAir();

		FindGround();
		LimitVelocity();
		FindWater();

		if ( state.WaterLevel < 2 )
			Fall();

		if ( state.IsOnGround )
			velocity.Z = 0;
	}

	// sets how fast the player climbs, or lets go of the ladder and returns false
	private bool HoldLadder( PlayerButtons buttons )
	{
		if ( buttons.HasFlag( PlayerButtons.Jump ) )
		{
			state.Type = MoveType.Walk;
			velocity = (forward_move < 0 ? -forward : forward) * LADDER_JUMP;

			if ( forward.Z >= 0 )
				velocity.Z += LADDER_JUMP_UP;

			return false;
		}

		var ahead = (buttons.HasFlag( PlayerButtons.Forward ) ? 1 : 0) - (buttons.HasFlag( PlayerButtons.Back ) ? 1 : 0);
		var aside = (buttons.HasFlag( PlayerButtons.MoveRight ) ? 1 : 0) - (buttons.HasFlag( PlayerButtons.MoveLeft ) ? 1 : 0);
		velocity = Vector.Zero;

		if ( ahead == 0 && aside == 0 )
			return true;

		var way = state.Ladder.Top - state.Ladder.Bottom;
		var up = Vector.Normalize( way );

		if ( Vector.Distance( origin, state.Ladder.Bottom + way * FindOnLadder() ) > LADDER_REACH )
		{
			state.Type = MoveType.Walk;
			return false;
		}

		var wish = Vector.Normalize( forward * ahead + right * aside );
		var turn = MathF.Abs( way.Z ) < LEVEL_LADDER ? 0 : LADDER_TURN;
		var goes_down = wish.Z >= 0 ? Vector.Dot( up, wish ) < -turn : -Vector.Dot( up, wish ) > turn;
		velocity = up * (goes_down ? -settings.LadderSpeed : settings.LadderSpeed);
		return true;
	}

	// moves along the ladder but not past its ends, which only the server lets the player leave by
	private void ClimbLadder()
	{
		FindWater();
		state.IsOnGround = false;
		var (start, start_velocity, before) = (origin, velocity, FindOnLadder());
		Slide();

		var after = FindOnLadder();
		var slack = 1 / Vector.Distance( state.Ladder.Top, state.Ladder.Bottom );

		if ( after > 1 + slack && after > before || after < -slack && after < before )
			(origin, velocity) = (start, start_velocity);
	}

	// returns how far up the ladder the player is, from 0 at the bottom to 1 at the top
	private float FindOnLadder()
	{
		var way = state.Ladder.Top - state.Ladder.Bottom;
		return Vector.Dot( origin - state.Ladder.Bottom, way ) / way.LengthSquared();
	}

	// starts leaving the water if there is an edge ahead that can be stood on
	private void TryClimbOut()
	{
		if ( velocity.Z < FALLS_IN )
			return;

		var ahead = new Vector( forward.X, forward.Y, 0 );
		ahead = ahead.LengthSquared() > 0 ? Vector.Normalize( ahead ) : ahead;

		if ( velocity.X * ahead.X + velocity.Y * ahead.Y < 0 )
			return;

		// source starts this from the middle of the player as if it were the feet
		var middle = origin + new Vector( 0, 0, Height / 2 );
		var wall = Trace( middle, middle + ahead * CLIMB_REACH );

		if ( wall.Fraction == 1 )
			return;

		var eyes = origin + new Vector( 0, 0, (state.IsDucked ? settings.DuckedEyeHeight : settings.EyeHeight) + CLIMB_ROOM );
		var edge = eyes + ahead * CLIMB_REACH;

		if ( Trace( eyes, edge ).Fraction < 1 )
			return;

		var floor = Trace( edge, edge - new Vector( 0, 0, CLIMB_DROP ) );

		if ( floor.Fraction == 1 || floor.Normal.Z < WALKABLE )
			return;

		velocity.Z = CLIMB_UP;
		state.ClimbTime = CLIMB_TIME;
		state.Climb = -wall.Normal * CLIMB_SPEED;
	}

	private void ClimbOut()
	{
		state.ClimbTime -= seconds * 1000;

		if ( state.ClimbTime <= 0 || state.WaterLevel == 0 )
			state.ClimbTime = 0;

		(velocity.X, velocity.Y) = (state.Climb.X, state.Climb.Y);
		Slide();
		FindWater();
	}

	// adds half a tick of gravity, once before and once after moving
	private void Fall()
	{
		velocity.Z -= settings.GravityScale * settings.Gravity * 0.5f * seconds;
	}

	private void LimitVelocity()
	{
		velocity = Vector.Clamp( velocity, new Vector( -settings.MaxVelocity ), new Vector( settings.MaxVelocity ) );
	}

	private void Jump()
	{
		if ( !state.IsOnGround || state.IsDucking && state.IsDucked )
			return;

		state.IsOnGround = false;
		velocity.Z = state.IsDucking || state.IsDucked ? settings.JumpPower : velocity.Z + settings.JumpPower;
		Fall();
		Hooks?.Jump( settings.JumpPower );
	}

	private void SlowDown()
	{
		var speed = velocity.Length();

		if ( speed < 0.1f )
			return;

		var drop = MathF.Max( settings.StopSpeed, speed ) * settings.Friction * state.Grip * seconds;
		velocity *= MathF.Max( 0, speed - drop ) / speed;
	}

	private void SpeedUp( Vector direction, float wanted, float limit, float acceleration )
	{
		var missing = limit - Vector.Dot( velocity, direction );

		if ( missing > 0 )
			velocity += direction * MathF.Min( missing, acceleration * wanted * seconds * state.Grip );
	}

	// returns the level direction and speed the player wants to go at
	private (Vector Direction, float Speed) ReadWish()
	{
		var ahead = new Vector( forward.X, forward.Y, 0 );
		var wish = (ahead.LengthSquared() > 0 ? Vector.Normalize( ahead ) : ahead) * forward_move + right * side_move;
		var speed = wish.Length();
		return speed == 0 ? (Vector.Zero, 0) : (wish / speed, MathF.Min( speed, max_speed ));
	}

	private void MoveOnGround()
	{
		var (direction, speed) = ReadWish();
		velocity.Z = 0;
		SpeedUp( direction, speed, speed, settings.Accelerate );
		velocity.Z = 0;

		if ( velocity.Length() < 1 )
		{
			velocity = Vector.Zero;
			return;
		}

		var target = origin + new Vector( velocity.X, velocity.Y, 0 ) * seconds;
		var trace = Trace( origin, target );

		if ( trace.Fraction == 1 )
			origin = trace.End;
		else
			Step();

		StayOnGround();
	}

	private void MoveInAir()
	{
		var (direction, speed) = ReadWish();
		SpeedUp( direction, speed, MathF.Min( speed, AIR_SPEED ), settings.AirAccelerate );
		Slide();
	}

	// goes over a low obstacle if that gets further than sliding along it
	private void Step()
	{
		var (start, start_velocity) = (origin, velocity);
		Slide();
		var (low, low_velocity) = (origin, velocity);

		(origin, velocity) = (start, start_velocity);
		var up = Trace( origin, origin + new Vector( 0, 0, settings.StepSize + GAP ) );

		if ( !up.IsStuck )
			origin = up.End;

		Slide();
		var down = Trace( origin, origin - new Vector( 0, 0, settings.StepSize + GAP ) );

		if ( down.Normal.Z < WALKABLE )
		{
			(origin, velocity) = (low, low_velocity);
			return;
		}

		if ( !down.IsStuck )
			origin = down.End;

		if ( LevelDistance( low, start ) > LevelDistance( origin, start ) )
			(origin, velocity) = (low, low_velocity);
		else
			velocity.Z = low_velocity.Z;
	}

	private static float LevelDistance( Vector a, Vector b )
	{
		return (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
	}

	// follows the floor down slopes and steps
	private void StayOnGround()
	{
		var above = Trace( origin, origin + new Vector( 0, 0, GROUND_REACH ) ).End;
		var down = Trace( above, origin - new Vector( 0, 0, settings.StepSize ) );

		if ( down.Fraction is > 0 and < 1 && !down.IsStuck && down.Normal.Z >= WALKABLE && MathF.Abs( origin.Z - down.End.Z ) > GAP / 2 )
			origin = down.End;
	}

	// moves as far as possible, sliding along whatever is in the way
	private void Slide()
	{
		var planes = new List<Vector>();
		var first = velocity;
		var before = velocity;
		var left = seconds;
		var moved = 0f;

		for ( var bump = 0; bump < MAX_BUMPS && velocity != Vector.Zero; bump++ )
		{
			var trace = Trace( origin, origin + velocity * left );
			moved += trace.Fraction;

			if ( trace.IsBuried )
			{
				velocity = Vector.Zero;
				return;
			}

			if ( trace.Fraction > 0 )
			{
				origin = trace.End;
				before = velocity;
				planes.Clear();
			}

			if ( trace.Fraction == 1 )
				return;

			left -= left * trace.Fraction;

			if ( planes.Count >= MAX_PLANES )
			{
				velocity = Vector.Zero;
				return;
			}

			planes.Add( trace.Normal );

			if ( planes.Count == 1 && !state.IsOnGround )
			{
				velocity = before = Deflect( before, trace.Normal );
				continue;
			}

			if ( !TryDeflect( before, planes ) || Vector.Dot( velocity, first ) <= 0 )
			{
				velocity = Vector.Zero;
				break;
			}
		}

		if ( moved == 0 )
			velocity = Vector.Zero;
	}

	// finds a way along every surface touched so far, returning false if there is none
	private bool TryDeflect( Vector before, List<Vector> planes )
	{
		foreach ( var plane in planes )
		{
			velocity = Deflect( before, plane );

			if ( planes.All( other => other == plane || Vector.Dot( velocity, other ) >= 0 ) )
				return true;
		}

		if ( planes.Count != 2 )
			return false;

		// along the crease between the two
		var crease = Vector.Cross( planes[0], planes[1] );

		if ( crease.LengthSquared() == 0 )
			return false;

		crease = Vector.Normalize( crease );
		velocity = crease * Vector.Dot( crease, velocity );
		return true;
	}

	// returns a velocity without the part that goes into a surface
	private static Vector Deflect( Vector velocity, Vector normal )
	{
		var result = velocity - normal * Vector.Dot( velocity, normal );
		var into = Vector.Dot( result, normal );
		return into < 0 ? result - normal * into : result;
	}

	private void Swim( bool holds_jump )
	{
		var wish = forward * forward_move + right * side_move;

		if ( holds_jump )
			wish.Z += max_speed;
		else if ( forward_move == 0 && side_move == 0 )
			wish.Z -= SINK_SPEED;
		else
			wish.Z += Math.Clamp( forward_move * forward.Z * 2, 0, max_speed );

		var wanted = MathF.Min( wish.Length(), max_speed ) * WATER_SLOWDOWN;
		var speed = velocity.Length();
		var kept = MathF.Max( 0, speed - seconds * speed * settings.Friction * state.Grip );
		velocity = kept < 0.1f || speed == 0 ? Vector.Zero : velocity * (kept / speed);

		if ( wanted >= 0.1f && wanted > kept )
			velocity += Vector.Normalize( wish ) * MathF.Min( wanted - kept, settings.WaterAccelerate * wanted * seconds * state.Grip );

		// steps can be walked up while wading
		if ( state.IsOnGround && Trace( origin, origin + velocity * seconds ).Fraction < 1 )
			Step();
		else
			Slide();
	}

	// flies at a fixed speed in the direction of the keys, as gmod does unlike source
	private void Fly( PlayerButtons buttons )
	{
		var wish = forward * Math.Sign( forward_move ) + right * Math.Sign( side_move );

		if ( buttons.HasFlag( PlayerButtons.Jump ) )
			wish += Vector.UnitZ;

		var speed = settings.NoclipSpeed * NOCLIP_UNIT;

		if ( buttons.HasFlag( PlayerButtons.Speed ) )
			speed *= NOCLIP_FAST;

		if ( buttons.HasFlag( PlayerButtons.Duck ) )
			speed *= NOCLIP_SLOW;

		velocity = wish == Vector.Zero ? wish : Vector.Normalize( wish ) * speed;
		origin += velocity * seconds;
	}

	// starts, continues or ends ducking
	private void Duck( bool is_held, bool was_held )
	{
		if ( is_held != was_held && is_held != state.IsDucked )
		{
			state.IsDucking = true;
			state.DuckTime = DUCK_TIMER;
		}

		var elapsed = (DUCK_TIMER - state.DuckTime) / 1000;

		if ( is_held && !state.IsDucked && (elapsed >= settings.DuckSeconds || !state.IsOnGround || !state.IsDucking) )
			SetDucked( true );
		else if ( !is_held && state.IsDucked && (elapsed >= settings.StandSeconds || !state.IsOnGround || !state.IsDucking) && CanStand() )
			SetDucked( false );
		else if ( is_held == state.IsDucked )
			state.IsDucking = false;

		if ( state.IsDucked && state.IsOnGround )
		{
			forward_move *= settings.DuckedSpeed;
			side_move *= settings.DuckedSpeed;
		}
	}

	private bool CanStand()
	{
		var target = state.IsOnGround ? origin : origin - new Vector( 0, 0, STAND_HEIGHT - DUCK_HEIGHT );
		return !Trace( target, target, STAND_HEIGHT ).IsStuck;
	}

	// changes size, pulling up the feet in the air
	private void SetDucked( bool is_ducked )
	{
		state.IsDucked = is_ducked;
		state.IsDucking = false;
		state.DuckTime = 0;

		if ( !state.IsOnGround )
			origin.Z += (STAND_HEIGHT - DUCK_HEIGHT) * (is_ducked ? 1 : -1);

		FindGround();
	}

	private void FindGround()
	{
		state.Grip = 1;
		var trace = velocity.Z > LEAVES_GROUND ? new MoveTrace( origin ) : Trace( origin, origin - new Vector( 0, 0, GROUND_REACH ) );
		state.IsOnGround = trace.Fraction < 1 && (trace.Normal.Z >= WALKABLE || IsCornerOnGround());

		if ( state.IsOnGround )
			velocity.Z = 0;
		else if ( velocity.Z > 0 )
			state.Grip = RISING_GRIP;
	}

	// returns true if a quarter of the feet stands on something level, where the whole touches a slope first
	private bool IsCornerOnGround()
	{
		for ( var i = 0; i < 4; i++ )
		{
			var half = new Vector( HALF_WIDTH / 2, HALF_WIDTH / 2, Height / 2 );
			var middle = origin + new Vector( i % 2 == 0 ? half.X : -half.X, i / 2 == 0 ? half.Y : -half.Y, half.Z );
			var trace = tracer( middle, middle - new Vector( 0, 0, GROUND_REACH ), half );

			if ( trace.Fraction < 1 && trace.Normal.Z >= WALKABLE )
				return true;
		}

		return false;
	}

	private void FindWater()
	{
		state.WaterLevel = !is_water( origin + new Vector( 0, 0, 1 ) ) ? 0
			: !is_water( origin + new Vector( 0, 0, Height / 2 ) ) ? 1
			: !is_water( origin + new Vector( 0, 0, state.IsDucked ? settings.DuckedEyeHeight : settings.EyeHeight ) ) ? 2 : 3;
	}

	// traces the player's own size from where their feet are
	private MoveTrace Trace( Vector from, Vector to )
	{
		return Trace( from, to, Height );
	}

	private MoveTrace Trace( Vector from, Vector to, float height )
	{
		var middle = new Vector( 0, 0, height / 2 );
		var trace = tracer( from + middle, to + middle, new Vector( HALF_WIDTH, HALF_WIDTH, height / 2 ) );
		trace.End = from + (to - from) * trace.Fraction;
		return trace;
	}
}
