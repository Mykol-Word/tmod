using Vector = System.Numerics.Vector3;

// one step of a player's movement, which scripts may change before and after it is taken
public sealed class MoveData
{
	public PlayerButtons Buttons { get; set; }
	public PlayerButtons OldButtons { get; set; }
	public float Forward { get; set; }
	public float Side { get; set; }
	public float Up { get; set; }
	public Vector Angles { get; set; }

	// the angles that forward and side are relative to
	public Vector MoveAngles { get; set; }

	// the lower of these two limits the speed, unless the second is 0
	public float MaxSpeed { get; set; }
	public float MaxClientSpeed { get; set; }

	public Vector Origin { get; set; }
	public Vector Velocity { get; set; }
}

// lets scripts take part in a player's movement
public interface IMoveHooks
{
	// called first, with the command that is about to be run
	void Setup( MoveData move, UserCommand command );

	// called before moving, returning true if the player was moved already
	bool Move( MoveData move );

	// called when the player jumps or comes down, with how fast
	void Jump( float speed );
	void Land( float speed, bool is_in_water );

	// called last, returning true if where the player got to is to be ignored
	bool Finish( MoveData move );
}
