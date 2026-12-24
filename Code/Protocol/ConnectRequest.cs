// the packet that asks to join, answering a challenge
public sealed record ConnectRequest
{
	private const int PROTOCOL_VERSION = 24;

	public Challenge Challenge { get; init; }
	public string PlayerName { get; init; }
	public string Password { get; init; }
	public string GameVersion { get; init; }
	public SteamTicket Ticket { get; init; }

	// returns the packet
	public byte[] ToPacket()
	{
		var writer = Connectionless.Begin( (byte)'k' );
		writer.WriteInt( PROTOCOL_VERSION );
		writer.WriteInt( Challenge.AuthProtocol );
		writer.WriteInt( Challenge.ServerChallenge );
		writer.WriteInt( Challenge.ClientChallenge );
		writer.WriteBits( Checksum( writer.ToArray() ), 32 );
		writer.WriteString( PlayerName );
		writer.WriteString( Password );
		writer.WriteString( GameVersion );
		writer.WriteUShort( (ushort)(sizeof( ulong ) + Ticket.Data.Length) );
		writer.WriteULong( Ticket.SteamId );
		writer.WriteBytes( Ticket.Data );
		return writer.ToArray();
	}

	// returns gmod's connect checksum, which only ever looks at the first byte
	private static uint Checksum( byte[] data )
	{
		var checksum = 0x1532c78u;
		uint first = data[0];

		for ( var i = 0; i < data.Length; i++ )
		{
			unchecked
			{
				checksum = ((checksum + first * 0x10) * 4 ^ 0x1532c60) * 3 - first * 0x44 - 0x11;
			}
		}

		return checksum;
	}
}
