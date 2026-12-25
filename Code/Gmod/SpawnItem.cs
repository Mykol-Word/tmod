// something the server can spawn, the command that does, and what is known of how it looks
public sealed record SpawnItem( string Name, string Command, string Category )
{
	// whether the command is for scripts here instead of the server
	public bool IsLocal { get; init; }

	// what gmod's lists call it, and the number of its list for the tool gun
	public string Class { get; init; } = "";
	public int Creator { get; init; }

	// a picture gmod's scripts give it, and its model
	public string Image { get; init; } = "";
	public string Model { get; init; } = "";

	// what is told about it, like who made it
	public string Notes { get; init; } = "";
	public bool IsAdminOnly { get; init; }

	// the weapons an npc can be given, of which it gets any
	public List<string> Weapons { get; init; } = new();
}
