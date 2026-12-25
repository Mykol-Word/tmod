// somebody on a server, as it tells those who are not on it
public sealed record ServerPlayer( string Name, int Score, float Seconds )
{
	private const byte REPLY = (byte)'D';
	private const int NO_CHALLENGE = -1;

	// returns the packet that asks who is on a server, with the server's challenge if it gave one
	public static byte[] Request( int challenge = NO_CHALLENGE )
	{
		var writer = Connectionless.Begin( (byte)'U' );
		writer.WriteInt( challenge );
		return writer.ToArray();
	}

	// returns the players in a reply, or null if the packet is something else
	public static List<ServerPlayer> Parse( byte[] packet )
	{
		var reader = Connectionless.Open( packet, REPLY );

		if ( reader is null )
			return null;

		var players = new List<ServerPlayer>();

		for ( var left = reader.ReadByte(); left > 0; left-- )
		{
			reader.ReadByte();
			players.Add( new ServerPlayer( LuaText.FromBytes( reader.ReadString() ), reader.ReadInt(), reader.ReadFloat() ) );
		}

		return players;
	}
}
