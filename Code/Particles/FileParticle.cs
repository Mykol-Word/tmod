using System;
using Vector = System.Numerics.Vector3;

// one of the pieces a particle system is made of
public sealed class FileParticle
{
	private const uint MIXER = 2654435761;

	public int Id { get; init; }

	// the time of its system when it was made, and how many seconds it lasts
	public float Created { get; init; }
	public float Life { get; set; } = 1;
	public bool IsDead { get; set; }

	// where it is and was a step ago, which together say how fast it goes
	public Vector Position { get; set; }
	public Vector Previous { get; set; }

	// half its size
	public float Radius { get; set; }

	// how far it is turned towards the eyes and around itself, in radians
	public float Rotation { get; set; }
	public float RotationSpeed { get; set; }
	public float Yaw { get; set; }

	public Vector Colour { get; set; }
	public float Alpha { get; set; }
	public int Sequence { get; set; }
	public int SecondSequence { get; set; }

	// how many seconds of its way its trail covers
	public float TrailLength { get; set; } = 0.1f;

	// what it started with
	public float FirstRadius { get; private set; }
	public float FirstAlpha { get; private set; }
	public Vector FirstColour { get; private set; }

	// remembers what it is like now as what it started with
	public void Begin()
	{
		(FirstRadius, FirstAlpha, FirstColour) = (Radius, Alpha, Colour);
	}

	// returns a number from 0 to 1 that is always the same for this particle and salt
	public float GetRandom( int salt )
	{
		var bits = ((uint)Id + (uint)salt * 7919 + 1) * MIXER;
		bits = (bits ^ bits >> 15) * 2246822519;
		return ((bits ^ bits >> 13) & 0xffffff) / (float)0x1000000;
	}

	public float GetRandom( int salt, float low, float high, float exponent = 1 )
	{
		var share = GetRandom( salt );
		return low + (high - low) * (exponent == 1 ? share : MathF.Pow( share, exponent ));
	}
}
