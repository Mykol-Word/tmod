using System;
using System.Buffers.Binary;
using System.Numerics;

// luajit's operations on the bits of whole numbers
public static class LuaBitLibrary
{
	// adding this leaves the low bits of a whole number at the end of a double
	private const double TO_BITS = 6755399441055744.0;

	public static void Add( LuaRuntime runtime )
	{
		runtime.AddLibrary( "bit",
			("arshift", call => call.Return( Bits( call, 1 ) >> (Bits( call, 2 ) & 31) )),
			("band", call => Fold( call, ( a, b ) => a & b )),
			("bnot", call => call.Return( ~Bits( call, 1 ) )),
			("bor", call => Fold( call, ( a, b ) => a | b )),
			("bswap", call => call.Return( BinaryPrimitives.ReverseEndianness( Bits( call, 1 ) ) )),
			("bxor", call => Fold( call, ( a, b ) => a ^ b )),
			("lshift", call => call.Return( Bits( call, 1 ) << (Bits( call, 2 ) & 31) )),
			("rol", call => call.Return( (int)BitOperations.RotateLeft( (uint)Bits( call, 1 ), Bits( call, 2 ) & 31 ) )),
			("ror", call => call.Return( (int)BitOperations.RotateRight( (uint)Bits( call, 1 ), Bits( call, 2 ) & 31 ) )),
			("rshift", call => call.Return( (int)((uint)Bits( call, 1 ) >> (Bits( call, 2 ) & 31)) )),
			("tobit", call => call.Return( Bits( call, 1 ) )),
			("tohex", ToHex) );
	}

	private static int Bits( LuaCall call, int index )
	{
		return (int)BitConverter.DoubleToInt64Bits( call.Number( index ) + TO_BITS );
	}

	private static int Fold( LuaCall call, Func<int, int, int> combine )
	{
		var result = Bits( call, 1 );

		for ( var i = 2; i <= call.Count; i++ )
		{
			result = combine( result, Bits( call, i ) );
		}

		return call.Return( result );
	}

	// gives a number's last hex digits, in capitals if their count is negative
	private static int ToHex( LuaCall call )
	{
		var digits = call.Count > 1 ? Bits( call, 2 ) : 8;
		var count = Math.Min( 8, Math.Abs( (long)digits ) );
		var text = Bits( call, 1 ).ToString( digits < 0 ? "X8" : "x8" );
		return call.Return( text[(int)(8 - count)..] );
	}
}
