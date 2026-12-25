using System;

// an ordered conversation with a server, on top of datagrams that may be lost
// sequencing and fragments follow leysourceengineclient by leystryku (mit), updated to gmod's current format
public sealed class NetChannel
{
	private const byte FLAG_RELIABLE = 1 << 0;
	private const byte FLAG_CHOKED = 1 << 4;
	private const byte FLAG_CHALLENGE = 1 << 5;
	private const int STREAMS = 2;
	private const int SUBCHANNEL_BITS = 4;
	private const int CHECKED_OFFSET = 11;
	private const int MIN_PACKET = 16;

	private readonly int challenge;
	private readonly Action<byte[]> send;
	private readonly FragmentSender sender = new();
	private readonly FragmentReceiver[] receivers = { new(), new() };
	private int out_sequence = 1;
	private int in_sequence;
	private int in_reliable_state;
	private bool has_received;

	// the number of the next packet, and of the last one the server has
	public int NextSequence => out_sequence;
	public int Acknowledged { get; private set; }

	// true if the server is waiting for a packet, to confirm or get reliable data
	public bool IsDue => has_received || sender.IsDue;

	// raised with each block of net messages, in order
	public event Action<BitReader> OnMessages;

	// raised with the name and contents of each file the server sends
	public event Action<string, byte[]> OnFile;

	public NetChannel( int challenge, Action<byte[]> send )
	{
		this.challenge = challenge;
		this.send = send;
	}

	// queues net messages that must arrive
	public void SendReliable( BitWriter messages )
	{
		sender.Queue( messages );
	}

	// drops the reliable messages that have not been sent yet
	public void Forget()
	{
		sender.Forget();
	}

	// sends one packet with any due reliable data, and messages that may be lost
	public void Transmit( BitWriter unreliable )
	{
		var body = new BitWriter();
		body.WriteUShort( (ushort)in_reliable_state );
		body.WriteInt( challenge );

		var flags = FLAG_CHALLENGE;

		if ( sender.Write( body, out_sequence ) )
			flags |= FLAG_RELIABLE;

		body.WriteBitsFrom( unreliable );

		while ( CHECKED_OFFSET * 8 + body.Position < MIN_PACKET * 8 )
		{
			body.WriteByte( 0 );
		}

		var bytes = body.ToArray();
		var packet = new BitWriter();
		packet.WriteInt( out_sequence );
		packet.WriteInt( in_sequence );
		packet.WriteByte( flags );
		packet.WriteUShort( Checksum( bytes ) );
		packet.WriteBytes( bytes );

		out_sequence++;
		has_received = false;
		send( packet.ToArray() );
	}

	// takes in one packet, ignoring it if it is stale or damaged
	public void Receive( byte[] packet )
	{
		if ( packet.Length < CHECKED_OFFSET )
			return;

		var reader = new BitReader( packet );
		var sequence = reader.ReadInt();
		var acknowledged = reader.ReadInt();
		var flags = reader.ReadByte();

		if ( reader.ReadUShort() != Checksum( packet.AsSpan( CHECKED_OFFSET ) ) || sequence <= in_sequence )
			return;

		var server_state = reader.ReadUShort();

		if ( (flags & FLAG_CHOKED) != 0 )
			reader.ReadByte();

		if ( (flags & FLAG_CHALLENGE) != 0 && reader.ReadInt() != challenge )
			return;

		sender.Acknowledge( server_state, acknowledged );
		in_sequence = sequence;
		Acknowledged = acknowledged;

		if ( (flags & FLAG_RELIABLE) != 0 && !ReceiveReliable( reader ) )
			return;

		OnMessages?.Invoke( reader );
	}

	// takes in the reliable part of a packet, returning false if the rest cannot be used
	private bool ReceiveReliable( BitReader reader )
	{
		var subchannel = 1 << (int)reader.ReadBits( SUBCHANNEL_BITS );

		for ( var i = 0; i < STREAMS; i++ )
		{
			if ( reader.ReadBit() && !receivers[i].Read( reader ) )
				return false;
		}

		in_reliable_state ^= subchannel;
		has_received = true;

		foreach ( var receiver in receivers )
		{
			if ( !receiver.TryFinish( out var data, out var name ) )
				continue;

			if ( name is null )
				OnMessages?.Invoke( new BitReader( data ) );
			else
				OnFile?.Invoke( name, data );
		}

		return true;
	}

	// returns the packet checksum, both halves of a crc32 folded together
	private static ushort Checksum( ReadOnlySpan<byte> data )
	{
		var crc = Crc32.Compute( data );
		return (ushort)(crc ^ crc >> 16);
	}
}
