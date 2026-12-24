using System;
using System.Text;

// random numbers that come out the same on the server, from a name and a seed
public static class SharedRandom
{
	private const int TABLE_SIZE = 32;
	private const int WARM_UP = 8;
	private const int MULTIPLIER = 16807;
	private const int MODULUS = int.MaxValue;
	private const int DIVISOR = 1 + (MODULUS - 1) / TABLE_SIZE;
	private const double LARGEST = 1 - 1.2e-7;

	// returns a number between two others
	public static float Get( int seed, string name, int extra_seed, float low, float high )
	{
		var hash = (int)Crc32.Compute( [.. BitConverter.GetBytes( seed ), .. BitConverter.GetBytes( extra_seed ), .. Encoding.Latin1.GetBytes( name )] );
		return low + Generate( hash ) * (high - low);
	}

	// returns the first number the minimal standard generator with a shuffled table gives, from 0 to 1
	private static float Generate( int seed )
	{
		long state = seed < 0 ? -(long)seed : seed;
		state = Math.Max( state, 1 );
		var table = new long[TABLE_SIZE];

		for ( var i = TABLE_SIZE + WARM_UP - 1; i >= 0; i-- )
		{
			state = state * MULTIPLIER % MODULUS;

			if ( i < TABLE_SIZE )
				table[i] = state;
		}

		var picked = table[table[0] / DIVISOR];
		return (float)Math.Min( picked * (1.0 / MODULUS), LARGEST );
	}
}
