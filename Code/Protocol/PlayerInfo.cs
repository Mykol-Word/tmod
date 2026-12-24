// who a player on the server is
public sealed record PlayerInfo( string Name, long SteamId, int UserId, string NetworkId )
{
	private const int NAME_SIZE = 128;
	private const long FIRST_ACCOUNT = 76561197960265728;

	// reads a player's entry in the server's player table, whose steam id is 0 for bots
	public static PlayerInfo Parse( byte[] data )
	{
		var name = new BitReader( data ).ReadString();
		var reader = new BitReader( data );
		reader.ReadBytes( NAME_SIZE );
		var user_id = reader.ReadInt();
		var network_id = reader.ReadString();
		return new PlayerInfo( name, ReadSteamId( network_id ), user_id, network_id );
	}

	// returns the 64 bit form of an id like STEAM_0:1:2345, or 0 if it is something else
	private static long ReadSteamId( string id )
	{
		var parts = id.Split( ':' );
		return parts.Length == 3 && int.TryParse( parts[1], out var low ) && int.TryParse( parts[2], out var high ) ? FIRST_ACCOUNT + high * 2L + low : 0;
	}
}
