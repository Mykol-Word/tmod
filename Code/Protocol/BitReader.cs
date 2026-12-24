using System;
using System.IO;
using System.Text;

// reads source engine bit packed data, least significant bit first
public sealed class BitReader
{
	private readonly byte[] data;
	private readonly int length;

	public int Position { get; private set; }
	public int Remaining => length - Position;

	public BitReader( byte[] data ) : this( data, data.Length * 8 )
	{
	}

	// reads data whose last byte may be only partly used
	public BitReader( byte[] data, int bits )
	{
		this.data = data;
		length = bits;
	}

	// goes back to an earlier position
	public void Return( int position )
	{
		if ( position < 0 || position > Position )
			throw new ArgumentOutOfRangeException( nameof( position ) );

		Position = position;
	}

	// returns the next bits as an unsigned number, throwing past the end of the data
	public uint ReadBits( int count )
	{
		if ( count < 0 || count > 32 )
			throw new ArgumentOutOfRangeException( nameof( count ) );

		if ( count > Remaining )
			throw new InvalidDataException( $"read of {count} bits with {Remaining} left" );

		ulong value = 0;
		var read = 0;

		while ( read < count )
		{
			var offset = Position & 7;
			var take = Math.Min( 8 - offset, count - read );
			var bits = (ulong)(data[Position >> 3] >> offset) & ((1ul << take) - 1);
			value |= bits << read;
			read += take;
			Position += take;
		}

		return (uint)value;
	}

	// returns the next bits as a two's complement number
	public int ReadSignedBits( int count )
	{
		var shift = 32 - count;
		return (int)(ReadBits( count ) << shift) >> shift;
	}

	// returns the next single bit
	public bool ReadBit()
	{
		return ReadBits( 1 ) != 0;
	}

	// returns the next 8 bits
	public byte ReadByte()
	{
		return (byte)ReadBits( 8 );
	}

	// returns the next 16 bits
	public ushort ReadUShort()
	{
		return (ushort)ReadBits( 16 );
	}

	// returns the next 32 bits as a signed number
	public int ReadInt()
	{
		return (int)ReadBits( 32 );
	}

	// returns the next 64 bits
	public ulong ReadULong()
	{
		var low = ReadBits( 32 );
		return low | (ulong)ReadBits( 32 ) << 32;
	}

	// returns the next 32 bits as a float
	public float ReadFloat()
	{
		return BitConverter.Int32BitsToSingle( ReadInt() );
	}

	// returns a protobuf style variable length number
	public uint ReadVarInt()
	{
		uint value = 0;

		for ( var shift = 0; shift < 35; shift += 7 )
		{
			var next = ReadByte();
			value |= (uint)(next & 0x7f) << shift;

			if ( (next & 0x80) == 0 )
				return value;
		}

		throw new InvalidDataException( "variable length number is too long" );
	}

	// returns the next whole bytes
	public byte[] ReadBytes( int count )
	{
		if ( count < 0 || (long)count * 8 > Remaining )
			throw new InvalidDataException( $"read of {count} bytes with {Remaining} bits left" );

		var bytes = new byte[count];

		for ( var i = 0; i < count; i++ )
		{
			bytes[i] = ReadByte();
		}

		return bytes;
	}

	// returns the next bits packed into bytes, for data that is read on its own later
	public byte[] ReadPacked( int bits )
	{
		if ( bits < 0 || bits > Remaining )
			throw new InvalidDataException( $"read of {bits} bits with {Remaining} left" );

		var bytes = new byte[(bits + 7) / 8];

		for ( var i = 0; i < bytes.Length; i++ )
		{
			bytes[i] = (byte)ReadBits( Math.Min( 8, bits - i * 8 ) );
		}

		return bytes;
	}

	// moves past bits without reading them, throwing past the end of the data
	public void Skip( int bits )
	{
		if ( bits < 0 || bits > Remaining )
			throw new InvalidDataException( $"skip of {bits} bits with {Remaining} left" );

		Position += bits;
	}

	// returns the text up to the next zero byte
	public string ReadString()
	{
		var bytes = new List<byte>();

		while ( true )
		{
			var next = ReadByte();

			if ( next == 0 )
				return Encoding.UTF8.GetString( bytes.ToArray() );

			bytes.Add( next );
		}
	}
}
