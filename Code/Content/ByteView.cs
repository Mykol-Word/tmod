using System;
using System.IO;
using System.Text;
using Vector = System.Numerics.Vector3;

// reads values at places in a file, throwing if they lie outside it
public readonly record struct ByteView( byte[] Data )
{
	public int Length => Data.Length;

	public byte Byte( int offset )
	{
		return Slice( offset, 1 )[0];
	}

	public short Short( int offset )
	{
		return BitConverter.ToInt16( Slice( offset, 2 ) );
	}

	public ushort UShort( int offset )
	{
		return BitConverter.ToUInt16( Slice( offset, 2 ) );
	}

	public int Int( int offset )
	{
		return BitConverter.ToInt32( Slice( offset, 4 ) );
	}

	public ulong Long( int offset )
	{
		return BitConverter.ToUInt64( Slice( offset, 8 ) );
	}

	public float Float( int offset )
	{
		return BitConverter.ToSingle( Slice( offset, 4 ) );
	}

	public float Half( int offset )
	{
		return (float)BitConverter.ToHalf( Slice( offset, 2 ) );
	}

	public Vector Vector( int offset )
	{
		return new Vector( Float( offset ), Float( offset + 4 ), Float( offset + 8 ) );
	}

	// returns how many items a list has, throwing if the file is too small to hold them
	public int Count( int offset, int item_size )
	{
		var count = Int( offset );

		if ( count < 0 || (long)count * item_size > Length )
			throw new InvalidDataException( $"list of {count} items does not fit" );

		return count;
	}

	// returns the text up to the next zero byte
	public string Text( int offset )
	{
		var rest = Slice( offset, Length - offset );
		var end = rest.IndexOf( (byte)0 );
		return Encoding.UTF8.GetString( end < 0 ? rest : rest.Slice( 0, end ) );
	}

	public ReadOnlySpan<byte> Slice( int offset, int length )
	{
		if ( offset < 0 || length < 0 || (long)offset + length > Length )
			throw new InvalidDataException( $"{length} bytes at {offset} lie outside the file" );

		return Data.AsSpan( offset, length );
	}
}
