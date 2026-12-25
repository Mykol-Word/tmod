using Vector = System.Numerics.Vector3;

// how far a box got on its way through the world
public struct MoveTrace
{
	public const int NO_SURFACE = -1;

	// from 0 to 1, where 1 is all the way
	public float Fraction;
	public Vector End;

	// the direction the surface it hit faces
	public Vector Normal;

	// the number the map has for what covers what it hit, or NO_SURFACE
	public int Surface;

	// true if it hit terrain
	public bool IsTerrain;

	// true if the box began inside something
	public bool IsStuck;

	// true if it never got out either
	public bool IsBuried;

	public MoveTrace( Vector end )
	{
		Fraction = 1;
		Surface = NO_SURFACE;
		End = end;
	}
}
