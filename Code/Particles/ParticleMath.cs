using System;
using Vector = System.Numerics.Vector3;

// the curves and noise particles are changed by
public static class ParticleMath
{
	// returns a share that starts and ends slowly
	public static float Ease( float share )
	{
		return share * share * (3 - 2 * share);
	}

	// returns a share that is bent towards its start or end, where 0.5 leaves it as it is
	public static float Bias( float share, float bias )
	{
		return bias is <= 0 or >= 1 ? share : share / ((1 / bias - 2) * (1 - share) + 1);
	}

	// returns where a value lies in one range as the same place in another
	public static float Remap( float value, float low, float high, float to_low, float to_high )
	{
		var share = high == low ? (value >= high ? 1 : 0) : Math.Clamp( (value - low) / (high - low), 0, 1 );
		return to_low + (to_high - to_low) * share;
	}

	// returns smooth random values from -1 to 1 that change with the place
	public static float GetNoise( Vector place )
	{
		if ( !float.IsFinite( place.LengthSquared() ) )
			return 0;

		var corner = new Vector( MathF.Floor( place.X ), MathF.Floor( place.Y ), MathF.Floor( place.Z ) );
		var inside = place - corner;
		var (x, y, z) = (Ease( inside.X ), Ease( inside.Y ), Ease( inside.Z ));
		var total = 0f;

		for ( var i = 0; i < 8; i++ )
		{
			var step = new Vector( i & 1, i >> 1 & 1, i >> 2 );
			var weight = (step.X == 0 ? 1 - x : x) * (step.Y == 0 ? 1 - y : y) * (step.Z == 0 ? 1 - z : z);
			total += Hash( corner + step ) * weight;
		}

		return total;
	}

	private static float Hash( Vector corner )
	{
		var bits = unchecked( (uint)(long)corner.X * 73856093 ^ (uint)(long)corner.Y * 19349663 ^ (uint)(long)corner.Z * 83492791 );
		bits = (bits ^ bits >> 15) * 2246822519;
		bits = (bits ^ bits >> 13) * 3266489917;
		return ((bits ^ bits >> 16) & 0xffffff) / (float)0x800000 - 1;
	}
}
