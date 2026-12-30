using System;
using System.IO;

// how a texture's pixels are stored
public enum VtfFormat
{
	Rgba8888 = 0,
	Abgr8888 = 1,
	Rgb888 = 2,
	Bgr888 = 3,
	Rgb565 = 4,
	I8 = 5,
	Ia88 = 6,
	A8 = 8,
	Rgb888Bluescreen = 9,
	Bgr888Bluescreen = 10,
	Argb8888 = 11,
	Bgra8888 = 12,
	Dxt1 = 13,
	Dxt3 = 14,
	Dxt5 = 15,
	Bgrx8888 = 16,
	Bgr565 = 17,
	Bgrx5551 = 18,
	Bgra4444 = 19,
	Dxt1Alpha = 20,
	Bgra5551 = 21,
	Uv88 = 22,
	Uvwq8888 = 23,
	Rgba16161616F = 24,
	Rgba16161616 = 25,
	Uvlx8888 = 26
}

// a source engine texture
public sealed class VtfFile
{
	private const int MAGIC = 0x00465456;
	private const int RESOURCES = 80;
	private const int RESOURCE_SIZE = 8;
	private const int HIGH_RESOLUTION = 0x30;
	private const int SHEET = 0x10;
	private const int LOW_RESOLUTION_BLOCK = 8;
	private const int CUBE_FLAG = 0x4000;
	private const int CUBE_FACES = 6;
	private const int MAX_SIZE = 16384;

	private readonly ByteView file;
	private readonly int start;
	private readonly int faces;

	public int Width { get; }
	public int Height { get; }
	public int Mips { get; }
	public int Frames { get; }
	public VtfFormat Format { get; }

	// the animations laid out in the image, or null if it is just one picture
	public SpriteSheet Sheet { get; }

	// true if the pixels are in blocks the graphics card reads itself
	public bool IsCompressed => Format is VtfFormat.Dxt1 or VtfFormat.Dxt1Alpha or VtfFormat.Dxt3 or VtfFormat.Dxt5;

	// reads what a texture is like, throwing if it is malformed
	public VtfFile( byte[] contents )
	{
		file = new ByteView( contents );

		if ( file.Int( 0 ) != MAGIC )
			throw new InvalidDataException( "not a vtf" );

		var minor = file.Int( 8 );
		Width = file.UShort( 16 );
		Height = file.UShort( 18 );
		Frames = Math.Max( 1, (int)file.UShort( 24 ) );
		Format = (VtfFormat)file.Int( 52 );
		Mips = Math.Max( 1, (int)file.Byte( 56 ) );

		if ( Width is 0 or > MAX_SIZE || Height is 0 or > MAX_SIZE || !Enum.IsDefined( Format ) )
			throw new InvalidDataException( $"unusual texture, {Width}x{Height} {Format}" );

		// older cube maps carry an extra picture of all six sides
		var has_sphere = minor < 5 && file.UShort( 26 ) != ushort.MaxValue;
		faces = (file.Int( 20 ) & CUBE_FLAG) == 0 ? 1 : has_sphere ? CUBE_FACES + 1 : CUBE_FACES;
		start = minor >= 3 ? FindPart( HIGH_RESOLUTION ) ?? throw new InvalidDataException( "texture has no pixels" ) : file.Int( 12 ) + GetPreviewSize();

		if ( minor >= 3 && FindPart( SHEET ) is { } sheet )
			Sheet = new SpriteSheet( file.Slice( sheet + 4, file.Count( sheet, 1 ) ).ToArray() );
	}

	// returns the pixels of a frame with every mip, smallest first, as blocks or as 8 bit rgba
	public byte[] GetPixels( int frame = 0 )
	{
		var sizes = Enumerable.Range( 0, Mips ).Select( mip => (Width: Math.Max( 1, Width >> mip ), Height: Math.Max( 1, Height >> mip )) ).Reverse().ToList();
		var result = new byte[sizes.Sum( mip => GetSpace( mip.Width, mip.Height ) )];
		var at = start;
		var end = 0;

		foreach ( var (width, height) in sizes )
		{
			var size = GetSize( width, height );
			var pixels = file.Slice( at + size * faces * frame, size );
			(IsCompressed ? pixels : Unpack( pixels, width * height )).CopyTo( result.AsSpan( end ) );
			at += size * faces * Frames;
			end += GetSpace( width, height );
		}

		return result;
	}

	// returns how many bytes a picture has once it is as blocks or as 8 bit rgba
	private int GetSpace( int width, int height )
	{
		return IsCompressed ? GetSize( width, height ) : width * height * 4;
	}

	// returns where a part starts according to the list of them newer files have, or null if it is not there
	private int? FindPart( int kind )
	{
		var count = file.Count( 68, RESOURCE_SIZE );

		for ( var i = 0; i < count; i++ )
		{
			var entry = RESOURCES + i * RESOURCE_SIZE;

			if ( (file.Int( entry ) & 0xffffff) == kind )
				return file.Int( entry + 4 );
		}

		return null;
	}

	// returns the size of the tiny preview that older files start with
	private int GetPreviewSize()
	{
		var width = file.Byte( 61 );
		var height = file.Byte( 62 );
		return width == 0 || height == 0 ? 0 : (width + 3) / 4 * ((height + 3) / 4) * LOW_RESOLUTION_BLOCK;
	}

	private int GetSize( int width, int height )
	{
		var blocks = (width + 3) / 4 * ((height + 3) / 4);

		return Format switch
		{
			VtfFormat.Dxt1 or VtfFormat.Dxt1Alpha => blocks * 8,
			VtfFormat.Dxt3 or VtfFormat.Dxt5 => blocks * 16,
			_ => width * height * GetPixelSize()
		};
	}

	private int GetPixelSize()
	{
		return Format switch
		{
			VtfFormat.I8 or VtfFormat.A8 => 1,
			VtfFormat.Rgb888 or VtfFormat.Bgr888 or VtfFormat.Rgb888Bluescreen or VtfFormat.Bgr888Bluescreen => 3,
			VtfFormat.Rgb565 or VtfFormat.Bgr565 or VtfFormat.Bgrx5551 or VtfFormat.Bgra5551 or VtfFormat.Bgra4444 or VtfFormat.Ia88 or VtfFormat.Uv88 => 2,
			VtfFormat.Rgba16161616F or VtfFormat.Rgba16161616 => 8,
			_ => 4
		};
	}

	private byte[] Unpack( ReadOnlySpan<byte> pixels, int count )
	{
		var size = GetPixelSize();
		var result = new byte[count * 4];

		for ( var i = 0; i < count; i++ )
		{
			var (red, green, blue, alpha) = UnpackPixel( pixels.Slice( i * size, size ) );
			result[i * 4] = red;
			result[i * 4 + 1] = green;
			result[i * 4 + 2] = blue;
			result[i * 4 + 3] = alpha;
		}

		return result;
	}

	private (byte, byte, byte, byte) UnpackPixel( ReadOnlySpan<byte> pixel )
	{
		switch ( Format )
		{
			case VtfFormat.Abgr8888:
				return (pixel[3], pixel[2], pixel[1], pixel[0]);
			case VtfFormat.Rgb888:
				return (pixel[0], pixel[1], pixel[2], 255);
			case VtfFormat.Bgr888:
			case VtfFormat.Bgrx8888:
				return (pixel[2], pixel[1], pixel[0], 255);
			// pure blue stands for nothing being there
			case VtfFormat.Rgb888Bluescreen:
				return (pixel[0], pixel[1], pixel[2], GetBlueAlpha( pixel[0], pixel[1], pixel[2] ));
			case VtfFormat.Bgr888Bluescreen:
				return (pixel[2], pixel[1], pixel[0], GetBlueAlpha( pixel[2], pixel[1], pixel[0] ));
			case VtfFormat.I8:
				return (pixel[0], pixel[0], pixel[0], 255);
			case VtfFormat.Ia88:
				return (pixel[0], pixel[0], pixel[0], pixel[1]);
			case VtfFormat.A8:
				return (255, 255, 255, pixel[0]);
			case VtfFormat.Argb8888:
				return (pixel[1], pixel[2], pixel[3], pixel[0]);
			case VtfFormat.Bgra8888:
				return (pixel[2], pixel[1], pixel[0], pixel[3]);
			case VtfFormat.Uv88:
				return (pixel[0], pixel[1], 255, 255);
			case VtfFormat.Rgba16161616F:
				return (ToByte( pixel ), ToByte( pixel.Slice( 2 ) ), ToByte( pixel.Slice( 4 ) ), 255);
			case VtfFormat.Rgba16161616:
				return (pixel[1], pixel[3], pixel[5], pixel[7]);
			case VtfFormat.Rgb565:
			case VtfFormat.Bgr565:
			case VtfFormat.Bgrx5551:
			case VtfFormat.Bgra5551:
			case VtfFormat.Bgra4444:
				return UnpackSmall( BitConverter.ToUInt16( pixel ) );
			default:
				return (pixel[0], pixel[1], pixel[2], pixel[3]);
		}
	}

	// returns how solid a pixel is where pure blue is see through
	private static byte GetBlueAlpha( byte red, byte green, byte blue )
	{
		return (red, green, blue) == (0, 0, 255) ? (byte)0 : (byte)255;
	}

	// returns a pixel whose channels share 16 bits
	private (byte, byte, byte, byte) UnpackSmall( int bits )
	{
		return Format switch
		{
			VtfFormat.Rgb565 => (Widen( bits, 5 ), Widen( bits >> 5, 6 ), Widen( bits >> 11, 5 ), 255),
			VtfFormat.Bgr565 => (Widen( bits >> 11, 5 ), Widen( bits >> 5, 6 ), Widen( bits, 5 ), 255),
			VtfFormat.Bgra4444 => (Widen( bits >> 8, 4 ), Widen( bits >> 4, 4 ), Widen( bits, 4 ), Widen( bits >> 12, 4 )),
			_ => (Widen( bits >> 10, 5 ), Widen( bits >> 5, 5 ), Widen( bits, 5 ), Format == VtfFormat.Bgrx5551 || bits >> 15 != 0 ? (byte)255 : (byte)0)
		};
	}

	// returns the lowest bits of a value stretched to a whole byte
	private static byte Widen( int value, int bits )
	{
		var most = (1 << bits) - 1;
		return (byte)((value & most) * 255 / most);
	}

	// returns a bright channel as it looks on a normal screen
	private static byte ToByte( ReadOnlySpan<byte> half )
	{
		var light = (float)BitConverter.ToHalf( half );
		return (byte)(Math.Clamp( MathF.Pow( MathF.Max( 0, light ), 1 / 2.2f ), 0, 1 ) * 255);
	}
}
