using System;
using System.Text;

// writes source engine bit packed data, least significant bit first
public sealed class BitWriter
{
	private readonly List<byte> data = new();

	public int Position { get; private set; }

	// appends the low bits of a number
	public void WriteBits( uint value, int count )
	{
		if ( count < 0 || count > 32 )
			throw new ArgumentOutOfRangeException( nameof( count ) );

		for ( var i = 0; i < count; i++ )
		{
			if ( (Position & 7) == 0 )
				data.Add( 0 );

			if ( (value >> i & 1) != 0 )
				data[Position >> 3] |= (byte)(1 << (Position & 7));

			Position++;
		}
	}

	// appends a single bit
	public void WriteBit( bool value )
	{
		WriteBits( value ? 1u : 0u, 1 );
	}

	// appends 8 bits
	public void WriteByte( byte value )
	{
		WriteBits( value, 8 );
	}

	// appends 16 bits
	public void WriteUShort( ushort value )
	{
		WriteBits( value, 16 );
	}

	// appends a signed 32 bit number
	public void WriteInt( int value )
	{
		WriteBits( (uint)value, 32 );
	}

	// appends 64 bits
	public void WriteULong( ulong value )
	{
		WriteBits( (uint)value, 32 );
		WriteBits( (uint)(value >> 32), 32 );
	}

	// appends a 32 bit float
	public void WriteFloat( float value )
	{
		WriteInt( BitConverter.SingleToInt32Bits( value ) );
	}

	// appends a protobuf style variable length number
	public void WriteVarInt( uint value )
	{
		while ( value > 0x7f )
		{
			WriteByte( (byte)(value | 0x80) );
			value >>= 7;
		}

		WriteByte( (byte)value );
	}

	// appends whole bytes
	public void WriteBytes( byte[] bytes )
	{
		foreach ( var value in bytes )
		{
			WriteByte( value );
		}
	}

	// appends everything another writer holds, without padding it
	public void WriteBitsFrom( BitWriter other )
	{
		for ( var i = 0; i < other.Position; i++ )
		{
			WriteBits( (uint)other.data[i >> 3] >> (i & 7), 1 );
		}
	}

	// appends text and a closing zero byte
	public void WriteString( string text )
	{
		WriteBytes( Encoding.UTF8.GetBytes( text ) );
		WriteByte( 0 );
	}

	// returns everything written so far, padded to a whole byte
	public byte[] ToArray()
	{
		return data.ToArray();
	}
}
