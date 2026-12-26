// the server's answer to the first packet of joining, echoed back when connecting
public sealed record Challenge
{
	private const byte REPLY = (byte)'A';
	private const int MAGIC = 1515145523;
	private const int SHORT_REPLY_BITS = 32;
	private const int IDENTITY_BITS = 64;
	private const int FLAG_BITS = 8;

	public int ServerChallenge { get; init; }
	public int ClientChallenge { get; init; }
	public int AuthProtocol { get; init; }

	// who the server is to steam, which many leave out
	public ulong ServerSteamId { get; init; }
	public bool IsSecure { get; init; }

	// returns the packet that starts joining a server
	public static byte[] Request( int client_challenge )
	{
		var writer = Connectionless.Begin( (byte)'q' );
		writer.WriteInt( client_challenge );
		writer.WriteString( "0000000000" );
		return writer.ToArray();
	}

	// returns the join challenge in a reply, or null if the packet is something else
	public static Challenge Parse( byte[] packet )
	{
		var reader = Connectionless.Open( packet, REPLY );

		if ( reader is null || reader.Remaining <= SHORT_REPLY_BITS || reader.ReadInt() != MAGIC )
			return null;

		var server_challenge = reader.ReadInt();
		var client_challenge = reader.ReadInt();
		var auth_protocol = reader.ReadInt();
		reader.ReadBytes( reader.ReadUShort() );

		return new Challenge
		{
			ServerChallenge = server_challenge,
			ClientChallenge = client_challenge,
			AuthProtocol = auth_protocol,
			ServerSteamId = reader.Remaining >= IDENTITY_BITS ? reader.ReadULong() : 0,
			IsSecure = reader.Remaining >= FLAG_BITS && reader.ReadByte() != 0
		};
	}

	// returns the number a server wants repeated in a query, or null if the packet is something else
	public static int? ParseQuery( byte[] packet )
	{
		var reader = Connectionless.Open( packet, REPLY );
		return reader?.Remaining == SHORT_REPLY_BITS ? reader.ReadInt() : null;
	}
}
