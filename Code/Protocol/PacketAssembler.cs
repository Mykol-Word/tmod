using System;
using System.IO;

// undoes and applies the splitting and compression that happen below a netchannel
public sealed class PacketAssembler
{
	private const int SPLIT = -2;
	private const int COMPRESSED = -3;
	private const int SPLIT_HEADER_BYTES = 12;
	private const int MAX_PACKET = 1260;
	private const int MAX_PENDING = 16;

	private sealed class Pending
	{
		public byte[][] Parts;
		public int Missing;
	}

	private readonly Dictionary<int, Pending> pending = new();
	private int next_split = 1;

	// returns the whole packet, or null while parts of it are missing
	public byte[] Receive( byte[] datagram )
	{
		if ( datagram.Length < 4 )
			throw new InvalidDataException( "datagram too short" );

		var header = BitConverter.ToInt32( datagram );

		if ( header == SPLIT )
		{
			var whole = AddPart( datagram );
			return whole is null ? null : Receive( whole );
		}

		return header == COMPRESSED ? Lzss.Decompress( datagram.AsSpan( 4 ) ) : datagram;
	}

	// returns the datagrams that carry a packet, several if it is too large for one
	public IEnumerable<byte[]> Split( byte[] packet )
	{
		if ( packet.Length <= MAX_PACKET )
		{
			yield return packet;
			yield break;
		}

		var size = MAX_PACKET - SPLIT_HEADER_BYTES;
		var count = (packet.Length + size - 1) / size;
		var sequence = next_split++;

		for ( var i = 0; i < count; i++ )
		{
			var part = packet.AsSpan( i * size, Math.Min( size, packet.Length - i * size ) ).ToArray();
			var writer = new BitWriter();
			writer.WriteInt( SPLIT );
			writer.WriteInt( sequence );
			writer.WriteUShort( (ushort)(i << 8 | count) );
			writer.WriteUShort( (ushort)size );
			writer.WriteBytes( part );
			yield return writer.ToArray();
		}
	}

	// stores one part and returns the packet if it was the last one missing
	private byte[] AddPart( byte[] datagram )
	{
		if ( datagram.Length <= SPLIT_HEADER_BYTES )
			throw new InvalidDataException( "split packet too short" );

		var sequence = BitConverter.ToInt32( datagram, 4 );
		int count = datagram[8];
		int number = datagram[9];

		if ( number >= count )
			throw new InvalidDataException( $"split part {number} of {count}" );

		if ( !pending.TryGetValue( sequence, out var packet ) || packet.Parts.Length != count )
		{
			if ( pending.Count >= MAX_PENDING )
				pending.Clear();

			packet = new Pending { Parts = new byte[count][], Missing = count };
			pending[sequence] = packet;
		}

		if ( packet.Parts[number] is not null )
			return null;

		packet.Parts[number] = datagram.AsSpan( SPLIT_HEADER_BYTES ).ToArray();
		packet.Missing--;

		if ( packet.Missing > 0 )
			return null;

		pending.Remove( sequence );
		return packet.Parts.SelectMany( part => part ).ToArray();
	}
}
