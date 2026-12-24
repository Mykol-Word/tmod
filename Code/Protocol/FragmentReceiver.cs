using System;
using System.IO;

// collects one stream of reliable data that arrives spread over many packets
public sealed class FragmentReceiver
{
	public const int FRAGMENT_BITS = 12;
	public const int FRAGMENT_SIZE = 1 << FRAGMENT_BITS;
	public const int SIZE_BITS = 30;
	public const int COUNT_BITS = 5;

	private const int MAX_BYTES = 64 * 1024 * 1024;

	private byte[] data;
	private string file_name;
	private bool is_compressed;
	private int received;

	private int Total => (data.Length + FRAGMENT_SIZE - 1) / FRAGMENT_SIZE;

	// adds this packet's share of the stream, returning false if its beginning was never seen
	public bool Read( BitReader reader )
	{
		var is_whole = !reader.ReadBit();
		var start = 0;
		var count = 0;

		if ( !is_whole )
		{
			start = (int)reader.ReadBits( SIZE_BITS - FRAGMENT_BITS );
			count = (int)reader.ReadBits( COUNT_BITS );
		}

		if ( start == 0 )
		{
			Begin( reader, is_whole );
			count = is_whole ? Total : count;
		}

		if ( data is null )
			return false;

		if ( count == 0 || start + count > Total )
			throw new InvalidDataException( $"fragments {start}+{count} of {Total}" );

		var offset = start * FRAGMENT_SIZE;
		var length = Math.Min( count * FRAGMENT_SIZE, data.Length - offset );
		reader.ReadBytes( length ).CopyTo( data, offset );
		received += count;
		return true;
	}

	// returns true once with the finished data, and the name if it was a file
	public bool TryFinish( out byte[] finished, out string name )
	{
		finished = null;
		name = file_name;

		if ( data is null || received < Total )
			return false;

		finished = is_compressed ? Lzss.Decompress( data ) : data;
		data = null;
		return true;
	}

	// reads the header that comes with the first fragment
	private void Begin( BitReader reader, bool is_whole )
	{
		file_name = null;

		if ( !is_whole && reader.ReadBit() )
		{
			reader.ReadBits( 32 );
			file_name = reader.ReadString();
		}

		is_compressed = reader.ReadBit();

		if ( is_compressed )
			reader.ReadBits( SIZE_BITS );

		var size = is_whole ? reader.ReadVarInt() : reader.ReadBits( SIZE_BITS );

		if ( size == 0 || size > MAX_BYTES )
			throw new InvalidDataException( $"stream claims {size} bytes" );

		data = new byte[size];
		received = 0;
	}
}
