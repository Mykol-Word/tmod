using Vector = System.Numerics.Vector3;

// how far a box got on its way through the world
public struct MoveTrace
{
	// from 0 to 1, where 1 is all the way
	public float Fraction;
	public Vector End;

	// the direction the surface it hit faces
	public Vector Normal;

	// true if the box began inside something
	public bool IsStuck;

	// true if it never got out either
	public bool IsBuried;

	public MoveTrace( Vector end )
	{
		Fraction = 1;
		End = end;
	}
}
