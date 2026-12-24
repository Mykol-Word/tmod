// what a server says about itself before anyone connects
public sealed record ServerInfo
{
	private const byte REPLY = (byte)'I';

	public string Name { get; init; }
	public string Map { get; init; }
	public string Folder { get; init; }
	public string Gamemode { get; init; }
	public int Players { get; init; }
	public int MaxPlayers { get; init; }
	public int Bots { get; init; }
	public bool HasPassword { get; init; }
	public bool IsSecure { get; init; }
	public string Version { get; init; }

	// returns the packet that asks for server info, with the server's challenge if it gave one
	public static byte[] Request( int? challenge = null )
	{
		var writer = Connectionless.Begin( (byte)'T' );
		writer.WriteString( "Source Engine Query" );

		if ( challenge.HasValue )
			writer.WriteInt( challenge.Value );

		return writer.ToArray();
	}

	// returns the info in a reply, or null if the packet is something else
	public static ServerInfo Parse( byte[] packet )
	{
		var reader = Connectionless.Open( packet, REPLY );

		if ( reader is null )
			return null;

		reader.ReadByte();
		var name = reader.ReadString();
		var map = reader.ReadString();
		var folder = reader.ReadString();
		var gamemode = reader.ReadString();
		reader.ReadUShort();
		var players = reader.ReadByte();
		var max_players = reader.ReadByte();
		var bots = reader.ReadByte();
		reader.ReadBytes( 2 );

		return new ServerInfo
		{
			Name = name,
			Map = map,
			Folder = folder,
			Gamemode = gamemode,
			Players = players,
			MaxPlayers = max_players,
			Bots = bots,
			HasPassword = reader.ReadByte() != 0,
			IsSecure = reader.ReadByte() != 0,
			Version = reader.ReadString()
		};
	}
}
