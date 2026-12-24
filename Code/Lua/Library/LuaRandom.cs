using System;

// the random numbers of luajit (mit), as scripts on a server and its players can count on the same seed giving the same ones
public sealed class LuaRandom
{
	private const int WARM_UP = 10;
	private const ulong FRACTION = 0x000f_ffff_ffff_ffff;
	private const ulong ONE = 0x3ff0_0000_0000_0000;

	private static readonly (int K, int Q, int S)[] STEPS = { (63, 31, 18), (58, 19, 28), (55, 24, 7), (47, 21, 8) };

	private readonly ulong[] state = new ulong[4];

	public LuaRandom()
	{
		Seed( 0 );
	}

	// starts over from a number
	public void Seed( double seed )
	{
		for ( var i = 0; i < state.Length; i++ )
		{
			seed = seed * Math.PI + Math.E;
			var least = 1ul << (64 - STEPS[i].K);
			state[i] = (ulong)BitConverter.DoubleToInt64Bits( seed );

			if ( state[i] < least )
				state[i] += least;
		}

		for ( var i = 0; i < WARM_UP; i++ )
		{
			Next();
		}
	}

	// returns a number from zero up to but not including one
	public double Next()
	{
		var result = 0ul;

		for ( var i = 0; i < state.Length; i++ )
		{
			var (k, q, s) = STEPS[i];
			var value = state[i];
			value = (value << q ^ value) >> (k - s) ^ (value & ulong.MaxValue << (64 - k)) << s;
			state[i] = value;
			result ^= value;
		}

		return BitConverter.Int64BitsToDouble( (long)(result & FRACTION | ONE) ) - 1;
	}
}
