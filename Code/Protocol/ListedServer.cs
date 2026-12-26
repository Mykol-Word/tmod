using System;
using System.Text;

// a server in a list, by what steam or the server itself says about it
public sealed record ListedServer
{
	// how many bytes steam describes a server in
	public const int SIZE = 372;

	private const int IP_OFFSET = 4;
	private const int PING_OFFSET = 8;
	private const int MAP_OFFSET = 46;
	private const int TITLE_OFFSET = 78;
	private const int PLAYERS_OFFSET = 148;
	private const int MAX_PLAYERS_OFFSET = 152;
	private const int BOTS_OFFSET = 156;
	private const int PASSWORD_OFFSET = 160;
	private const int VERSION_OFFSET = 168;
	private const int NAME_OFFSET = 172;
	private const int TAGS_OFFSET = 236;
	private const int SHORT_TEXT = 32;
	private const int TEXT = 64;
	private const int LONG_TEXT = 128;

	public string Address { get; init; }
	public string Name { get; init; } = "";
	public string Map { get; init; } = "";

	// what the server calls its gamemode, and the short name gamemodes are told apart by
	public string GamemodeTitle { get; init; } = "";
	public string Gamemode { get; init; } = "";

	// the two letters of the country the server says it is in, or nothing
	public string Country { get; init; } = "";

	// how many people are on it, not counting bots
	public int Players { get; init; }
	public int MaxPlayers { get; init; }
	public bool HasPassword { get; init; }

	// the build of gmod it runs, as year, month and day in one number, or 0 if it does not say
	public int Version { get; init; }
	public bool IsTooOld => GameClient.IsTooOld( Version );

	// milliseconds to the server and back, or null if it did not answer
	public int? Ping { get; init; }

	// returns a server as steam describes it
	public static ListedServer Parse( ReadOnlySpan<byte> details )
	{
		var tags = ReadText( details, TAGS_OFFSET, LONG_TEXT );
		var title = ReadText( details, TITLE_OFFSET, TEXT );

		return new ListedServer
		{
			Address = $"{details[IP_OFFSET + 3]}.{details[IP_OFFSET + 2]}.{details[IP_OFFSET + 1]}.{details[IP_OFFSET]}:{BitConverter.ToUInt16( details )}",
			Name = ReadText( details, NAME_OFFSET, TEXT ),
			Map = ReadText( details, MAP_OFFSET, SHORT_TEXT ),
			GamemodeTitle = title,
			Gamemode = FindTag( tags, "gm" ) ?? title.ToLowerInvariant(),
			Country = FindTag( tags, "loc" ) ?? "",
			Players = CountPeople( BitConverter.ToInt32( details[PLAYERS_OFFSET..] ), BitConverter.ToInt32( details[BOTS_OFFSET..] ) ),
			MaxPlayers = BitConverter.ToInt32( details[MAX_PLAYERS_OFFSET..] ),
			HasPassword = details[PASSWORD_OFFSET] != 0,
			Version = BitConverter.ToInt32( details[VERSION_OFFSET..] ),
			Ping = BitConverter.ToInt32( details[PING_OFFSET..] )
		};
	}

	// returns a server by its own answer
	public static ListedServer From( string address, ServerInfo info, int ping )
	{
		return new ListedServer
		{
			Address = address,
			Name = Clean( LuaText.FromBytes( info.Name ) ),
			Map = Clean( info.Map ),
			GamemodeTitle = Clean( LuaText.FromBytes( info.Gamemode ) ),
			Gamemode = Clean( info.Gamemode ).ToLowerInvariant(),
			Players = CountPeople( info.Players, info.Bots ),
			MaxPlayers = info.MaxPlayers,
			HasPassword = info.HasPassword,
			Version = GameClient.ReadBuild( info.Version ),
			Ping = ping
		};
	}

	private static int CountPeople( int players, int bots )
	{
		return Math.Max( players - bots, 0 );
	}

	// returns what follows a name and a colon in a server's tags, or null
	private static string FindTag( string tags, string name )
	{
		foreach ( var tag in tags.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
		{
			if ( tag.StartsWith( $"{name}:" ) && tag.Length > name.Length + 1 )
				return tag[(name.Length + 1)..].ToLowerInvariant();
		}

		return null;
	}

	private static string ReadText( ReadOnlySpan<byte> details, int offset, int length )
	{
		var text = details.Slice( offset, length );
		var end = text.IndexOf( (byte)0 );
		return Clean( Encoding.UTF8.GetString( end < 0 ? text : text[..end] ) );
	}

	// returns text without what cannot be shown on one line
	private static string Clean( string text )
	{
		return new string( text.Where( letter => !char.IsControl( letter ) && letter != '\uFFFD' ).ToArray() ).Trim();
	}
}
