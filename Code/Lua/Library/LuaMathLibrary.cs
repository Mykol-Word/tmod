using System;

public static class LuaMathLibrary
{
	private const int EXPONENT_BIAS = 1022;

	public static void Add( LuaRuntime runtime )
	{
		var random = new LuaRandom();

		var math = runtime.AddLibrary( "math",
			("abs", call => call.Return( Math.Abs( call.Number( 1 ) ) )),
			("acos", call => call.Return( Math.Acos( call.Number( 1 ) ) )),
			("asin", call => call.Return( Math.Asin( call.Number( 1 ) ) )),
			("atan", call => call.Return( Math.Atan( call.Number( 1 ) ) )),
			("atan2", call => call.Return( Math.Atan2( call.Number( 1 ), call.Number( 2 ) ) )),
			("ceil", call => call.Return( Math.Ceiling( call.Number( 1 ) ) )),
			("cos", call => call.Return( Math.Cos( call.Number( 1 ) ) )),
			("cosh", call => call.Return( Math.Cosh( call.Number( 1 ) ) )),
			("deg", call => call.Return( call.Number( 1 ) * (180 / Math.PI) )),
			("exp", call => call.Return( Math.Exp( call.Number( 1 ) ) )),
			("floor", call => call.Return( Math.Floor( call.Number( 1 ) ) )),
			("fmod", call => call.Return( call.Number( 1 ) % call.Number( 2 ) )),
			("frexp", SplitExponent),
			("ldexp", call => call.Return( call.Number( 1 ) * Math.Pow( 2, call.Integer( 2 ) ) )),
			("log", call => call.Return( call.Count > 1 ? Math.Log( call.Number( 1 ), call.Number( 2 ) ) : Math.Log( call.Number( 1 ) ) )),
			("log10", call => call.Return( Math.Log10( call.Number( 1 ) ) )),
			("max", call => PickFrom( call, ( a, b ) => a > b )),
			("min", call => PickFrom( call, ( a, b ) => a < b )),
			("modf", SplitFraction),
			("pow", call => call.Return( Math.Pow( call.Number( 1 ), call.Number( 2 ) ) )),
			("rad", call => call.Return( call.Number( 1 ) * (Math.PI / 180) )),
			("random", call => MakeRandom( call, random )),
			("randomseed", call => Seed( call, random )),
			("sin", call => call.Return( Math.Sin( call.Number( 1 ) ) )),
			("sinh", call => call.Return( Math.Sinh( call.Number( 1 ) ) )),
			("sqrt", call => call.Return( Math.Sqrt( call.Number( 1 ) ) )),
			("tan", call => call.Return( Math.Tan( call.Number( 1 ) ) )),
			("tanh", call => call.Return( Math.Tanh( call.Number( 1 ) ) )) );

		math["mod"] = math["fmod"];
		math["huge"] = double.PositiveInfinity;
		math["pi"] = Math.PI;
	}

	private static int PickFrom( LuaCall call, Func<double, double, bool> is_better )
	{
		var best = call.Number( 1 );

		for ( var i = 2; i <= call.Count; i++ )
		{
			var number = call.Number( i );

			if ( is_better( number, best ) )
				best = number;
		}

		return call.Return( best );
	}

	private static int SplitFraction( LuaCall call )
	{
		var number = call.Number( 1 );
		var whole = Math.Truncate( number );
		return call.Return( whole, double.IsInfinity( number ) ? 0 : number - whole );
	}

	// gives a fraction from a half up to one, and the power of two that makes it the number again
	private static int SplitExponent( LuaCall call )
	{
		var number = call.Number( 1 );

		if ( number == 0 || !double.IsFinite( number ) )
			return call.Return( number, 0 );

		// the smallest numbers have no exponent of their own
		var is_tiny = Math.Abs( number ) < 1e-300;
		var bits = BitConverter.DoubleToInt64Bits( is_tiny ? number * Math.Pow( 2, 64 ) : number );
		var exponent = (int)(bits >> 52 & 0x7ff) - EXPONENT_BIAS;
		var fraction = BitConverter.Int64BitsToDouble( bits & ~(0x7ffL << 52) | (long)EXPONENT_BIAS << 52 );
		return call.Return( fraction, is_tiny ? exponent - 64 : exponent );
	}

	private static int MakeRandom( LuaCall call, LuaRandom random )
	{
		var number = random.Next();

		if ( call.Count == 0 )
			return call.Return( number );

		var low = call.Count > 1 ? call.Number( 1 ) : 1;
		var high = call.Number( call.Count > 1 ? 2 : 1 );

		return call.Return( Math.Floor( number * (high - low + 1) ) + low );
	}

	private static int Seed( LuaCall call, LuaRandom random )
	{
		random.Seed( call.Number( 1 ) );
		return call.Return();
	}
}
