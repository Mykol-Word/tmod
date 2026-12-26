// tells in plain words why a server was left
public static class Refusal
{
	private const string PREFIX = "#GameUI_";

	// what servers print to addresses they have blocked
	private const string BANNED = "Banned by server";

	private static readonly Dictionary<string, string> REASONS = new()
	{
		["ServerRejectSteam"] = "this server only lets in steam accounts that own garry's mod",
		["ServerRejectLANRestrict"] = "this server only lets in players on its own network",
		["ServerRejectBadPassword"] = "the password is wrong",
		["ServerRejectServerFull"] = "the server is full",
		["ServerRejectBanned"] = "you are banned from this server",
		["ServerRejectNewerVersion"] = "this server runs a newer version of garry's mod",
		["ServerRejectOldVersion"] = "this server runs an older version of garry's mod",
		["ServerRejectBadChallenge"] = "the server lost track of the connection, try again",
		["ServerAuthDisabled"] = "steam could not confirm who you are",
		["ServerInsecure"] = "this server needs a client with anti-cheat"
	};

	// returns a reason as the player should read it, leaving what servers write themselves as it is
	public static string Describe( string reason )
	{
		var text = LuaText.FromBytes( reason ?? "" ).Trim();
		if ( text == BANNED )
			return REASONS["ServerRejectBanned"];

		return text.StartsWith( PREFIX ) && REASONS.TryGetValue( text[PREFIX.Length..], out var known ) ? known : $"disconnected: {text}";
	}
}
