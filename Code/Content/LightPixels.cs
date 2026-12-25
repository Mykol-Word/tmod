using System;
using Vector = System.Numerics.Vector3;

// light as the pixels of a texture with four half precision numbers each
public static class LightPixels
{
	public const int SIZE = CHANNELS * NUMBER;

	private const int CHANNELS = 4;
	private const int NUMBER = 2;

	public static byte[] Pack( Vector[] light )
	{
		var pixels = new byte[light.Length * SIZE];

		for ( var i = 0; i < light.Length; i++ )
		{
			Write( pixels, i * SIZE, light[i].X );
			Write( pixels, i * SIZE + NUMBER, light[i].Y );
			Write( pixels, i * SIZE + NUMBER * 2, light[i].Z );
			Write( pixels, i * SIZE + NUMBER * 3, 1 );
		}

		return pixels;
	}

	// returns the light of one pixel
	public static Vector Read( ReadOnlySpan<byte> pixels, int index )
	{
		var pixel = pixels.Slice( index * SIZE, SIZE );
		return new Vector( Read( pixel ), Read( pixel[NUMBER..] ), Read( pixel[(2 * NUMBER)..] ) );
	}

	private static float Read( ReadOnlySpan<byte> number )
	{
		return (float)BitConverter.ToHalf( number );
	}

	private static void Write( byte[] pixels, int index, float value )
	{
		var bits = BitConverter.HalfToUInt16Bits( (Half)value );
		pixels[index] = (byte)bits;
		pixels[index + 1] = (byte)(bits >> 8);
	}
}
