using System;

// a server the player joined or marked before
public sealed class KnownServer
{
	public string Address { get; set; }
	public string Name { get; set; } = "";
	public bool IsFavorite { get; set; }
	public DateTime? Played { get; set; }
}

// the servers the player joined or marked before, kept between games
public static class KnownServers
{
	private const string FILE = "gmod/servers.json";
	private const int MAX_PLAYED = 30;

	private static List<KnownServer> all;

	private static List<KnownServer> All => all ??= FileSystem.Data.ReadJsonOrDefault( FILE, new List<KnownServer>() );

	public static IEnumerable<KnownServer> Favorites => All.Where( server => server.IsFavorite );
	public static IEnumerable<KnownServer> Played => All.Where( server => server.Played is not null ).OrderByDescending( server => server.Played );

	public static bool IsFavorite( string address )
	{
		return All.Exists( server => server.Address == address && server.IsFavorite );
	}

	// returns what a server called itself last, or its address
	public static string GetName( string address )
	{
		return All.Find( server => server.Address == address ) is { Name.Length: > 0 } known ? known.Name : address;
	}

	// marks a server as a favourite, or no longer as one
	public static void SetFavorite( string address, string name, bool is_favorite )
	{
		var server = Get( address, name );
		server.IsFavorite = is_favorite;
		Save();
	}

	// remembers that a server was joined
	public static void AddPlayed( string address, string name )
	{
		Get( address, name ).Played = DateTime.UtcNow;
		Save();
	}

	private static KnownServer Get( string address, string name )
	{
		var server = All.Find( known => known.Address == address );

		if ( server is null )
			All.Add( server = new KnownServer { Address = address } );

		if ( name.Length > 0 )
			server.Name = name;

		return server;
	}

	// keeps favourites and those played last
	private static void Save()
	{
		var recent = Played.Take( MAX_PLAYED ).ToHashSet();
		All.RemoveAll( server => !server.IsFavorite && !recent.Contains( server ) );
		FileSystem.Data.CreateDirectory( System.IO.Path.GetDirectoryName( FILE ) );
		FileSystem.Data.WriteJson( FILE, All );
	}
}
