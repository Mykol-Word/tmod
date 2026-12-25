using Vector = System.Numerics.Vector3;

// what particles need to know of the world around them
public interface IParticleWorld
{
	// returns where a line hits something and which way that faces, or null if nothing is in its way
	(Vector Position, Vector Normal)? Trace( Vector start, Vector end );

	// returns the light at a point, where 1 is as bright as an image is by itself
	Vector GetLight( Vector point );

	// logs a function particles are asked to do that is not made yet
	void ReportMissing( string function );
}

// a place a particle system is given, like its start or end
public struct ParticlePoint
{
	public Vector Position { get; set; }
	public Vector Angles { get; set; }

	// where it was a step ago
	public Vector Previous { get; set; }

	// how large the thing it is on is, or nothing
	public Vector Mins { get; set; }
	public Vector Maxs { get; set; }
}
