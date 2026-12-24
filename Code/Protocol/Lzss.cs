using System;
using System.IO;

// the source engine's own compression, used on packets, fragments and string tables
public static class Lzss
{
	private const uint MAGIC = 0x53535a4c;
	private const int HEADER_BYTES = 8;
	private const int MAX_SIZE = 64 * 1024 * 1024;

	// returns the original data, throwing if it is malformed or too large
	public static byte[] Decompress( ReadOnlySpan<byte> data )
	{
		if ( data.Length < HEADER_BYTES || BitConverter.ToUInt32( data ) != MAGIC )
			throw new InvalidDataException( "unknown compression" );

		var size = BitConverter.ToUInt32( data.Slice( 4 ) );

		if ( size > MAX_SIZE )
			throw new InvalidDataException( $"compressed data claims {size} bytes" );

		var output = new byte[size];
		var written = 0;
		var read = HEADER_BYTES;

		while ( true )
		{
			var commands = data[read++];

			for ( var bit = 0; bit < 8; bit++ )
			{
				if ( (commands >> bit & 1) == 0 )
				{
					output[written++] = data[read++];
					continue;
				}

				var distance = (data[read] << 4 | data[read + 1] >> 4) + 1;
				var count = (data[read + 1] & 0xf) + 1;
				read += 2;

				if ( count == 1 )
					return written == size ? output : throw new InvalidDataException( "compressed data ends early" );

				for ( var i = 0; i < count; i++ )
				{
					output[written] = output[written - distance];
					written++;
				}
			}
		}
	}
}
