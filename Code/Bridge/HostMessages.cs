// first byte after the type of a message about the player's own server; each is answered with a HostStatus as json
public enum HostFrame : byte
{
	Status,
	Install,
	Start,
	Stop
}

public enum HostState
{
	Missing,
	Installing,
	Ready,
	Running
}

// who can join the player's own server
public enum HostReach
{
	Alone,
	Network,
	Internet
}

// how the player's own server is doing, with why something did not work, or nothing; gamemodes are their files by name
public sealed record HostStatus( HostState State, float Progress, string Problem, string Address, string[] Maps, Dictionary<string, string> Gamemodes );

// what to start a server with; collection is that of the workshop whose addons it has, or 0
public sealed record HostSettings( string Map, string Gamemode, int Players, string Name, string Password, HostReach Reach, ulong Collection, Dictionary<string, string> Values );
