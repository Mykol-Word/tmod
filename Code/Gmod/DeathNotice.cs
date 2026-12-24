// a death to show in the kill feed, whose attacker is empty if there was none
public sealed record DeathNotice( string Attacker, string Inflictor, string Victim )
{
	public bool IsAttackerNpc { get; init; }
	public bool IsVictimNpc { get; init; }

	// true if the player on this computer did it
	public bool IsMine { get; init; }

	// returns a name fit to read, from one that may be a # and a class
	public static string GetTitle( string name )
	{
		if ( !name.StartsWith( '#' ) )
			return name;

		// names in gmod's language files are grouped with dots, and classes start with what kind they are
		var last = name[(name.LastIndexOf( '.' ) + 1)..];
		return last[(last.IndexOf( '_' ) + 1)..].TrimStart( '#' ).Replace( '_', ' ' );
	}
}
