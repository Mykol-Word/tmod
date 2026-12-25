using System;
using Vector = System.Numerics.Vector3;

public enum MoveType
{
	None = 0,
	Walk = 2,
	Noclip = 8,
	Observer = 10,
	Ladder = 9
}

// the line a player climbs along
public readonly record struct Ladder( Vector Top, Vector Bottom );

// where a player is and what they are in the middle of
public record struct MoveState
{
	public MoveType Type { get; set; }
	public Vector Origin { get; set; }
	public Vector Velocity { get; set; }
	public bool IsOnGround { get; set; }
	public bool IsDucked { get; set; }

	// true while on the way down or up
	public bool IsDucking { get; set; }

	// milliseconds left of the second that starts with ducking or standing up
	public float DuckTime { get; set; }

	// how much grip there is, which is less while rising
	public float Grip { get; set; }

	// 0 on land, 1 with feet in water, 2 to the waist and 3 to the eyes
	public int WaterLevel { get; set; }

	// milliseconds left of climbing out of water, and the level velocity that takes the player onto land
	public float ClimbTime { get; set; }
	public Vector Climb { get; set; }

	// what the player climbs, if they are on a ladder
	public Ladder Ladder { get; set; }

	// what was held during the last command
	public PlayerButtons Buttons { get; set; }
}

// a player's abilities and the server's rules
public sealed record MoveSettings
{
	public float Gravity { get; init; } = 600;
	public float Friction { get; init; } = 8;
	public float StopSpeed { get; init; } = 10;
	public float Accelerate { get; init; } = 10;
	public float AirAccelerate { get; init; } = 10;
	public float WaterAccelerate { get; init; } = 10;
	public float MaxVelocity { get; init; } = 3500;
	public float MaxSpeed { get; init; } = 10000;
	public float NoclipSpeed { get; init; } = 5;

	public float WalkSpeed { get; init; } = 200;
	public float SprintSpeed { get; init; } = 400;
	public float SlowWalkSpeed { get; init; } = 100;
	public float DuckedSpeed { get; init; } = 0.3f;
	public float DuckSeconds { get; init; } = 0.1f;
	public float StandSeconds { get; init; } = 0.1f;
	public float LadderSpeed { get; init; } = 200;
	public float JumpPower { get; init; } = 200;
	public float StepSize { get; init; } = 18;
	public float GravityScale { get; init; } = 1;
	public float EyeHeight { get; init; } = 64;
	public float DuckedEyeHeight { get; init; } = 28;
}
