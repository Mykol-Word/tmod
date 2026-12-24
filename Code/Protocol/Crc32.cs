using System;

public static class Crc32
{
	private const uint POLYNOMIAL = 0xedb88320;

	private static readonly uint[] TABLE = BuildTable();

	// returns the standard crc32 of the data
	public static uint Compute( ReadOnlySpan<byte> data )
	{
		var crc = uint.MaxValue;

		foreach ( var value in data )
		{
			crc = crc >> 8 ^ TABLE[(crc ^ value) & 0xff];
		}

		return ~crc;
	}

	// returns the crc of every single byte
	private static uint[] BuildTable()
	{
		var table = new uint[256];

		for ( uint i = 0; i < table.Length; i++ )
		{
			var crc = i;

			for ( var bit = 0; bit < 8; bit++ )
			{
				crc = (crc & 1) != 0 ? crc >> 1 ^ POLYNOMIAL : crc >> 1;
			}

			table[i] = crc;
		}

		return table;
	}
}
