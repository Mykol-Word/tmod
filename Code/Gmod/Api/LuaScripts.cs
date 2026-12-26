using System;

// the lua files a server sent, as the one folder gmod merges its own, addons' and gamemodes' into
public sealed class LuaScripts
{
	private const string ADDONS = "addons/";
	private const string LUA = "lua/";
	private const string GAMEMODES = "gamemodes/";
	private const string ENTITIES = "/entities/";

	private static readonly string[] SCRIPTED = ["weapons/", "entities/", "effects/"];

	private readonly IReadOnlyDictionary<string, byte[]> files;
	private readonly Dictionary<string, string> places = new( StringComparer.OrdinalIgnoreCase );

	public LuaScripts( IReadOnlyDictionary<string, byte[]> files )
	{
		this.files = files;
		Refresh();
	}

	// takes in files that came since
	public void Refresh()
	{
		places.Clear();

		// what comes later replaces what has the same path
		foreach ( var file in files.Keys.OrderBy( GetPriority ).ThenBy( file => file.ToLowerInvariant(), StringComparer.Ordinal ) )
		{
			places[GetPath( file )] = file;
		}
	}

	// returns a file's contents
	public byte[] Read( string file )
	{
		return files[file];
	}

	// returns the file a script means by a path, looking beside the script first, or null if there is none
	public string Find( string path, string from = "" )
	{
		var clean = Clean( path );
		var folder = GetPath( from );
		folder = folder[..(folder.LastIndexOf( '/' ) + 1)];
		return places.GetValueOrDefault( Clean( folder + clean ) ) ?? places.GetValueOrDefault( clean );
	}

	// returns the names of the files in a folder in alphabetical order, where an underscore comes before letters
	public List<string> GetFiles( string folder )
	{
		return GetNames( folder ).Where( name => !name.Contains( '/' ) ).ToList();
	}

	// returns the names of the folders in a folder, in alphabetical order
	public List<string> GetFolders( string folder )
	{
		return GetNames( folder ).Where( name => name.Contains( '/' ) ).Select( name => name[..name.IndexOf( '/' )] ).Distinct( StringComparer.OrdinalIgnoreCase ).ToList();
	}

	// returns the path a file has in the merged folder
	public static string GetPath( string file )
	{
		var path = file;

		if ( path.StartsWith( ADDONS ) )
			path = path[(path.IndexOf( '/', ADDONS.Length ) + 1)..];

		if ( path.StartsWith( LUA ) )
			return path[LUA.Length..];

		if ( !path.StartsWith( GAMEMODES ) )
			return path;

		path = path[GAMEMODES.Length..];
		var end = path.IndexOf( ENTITIES );
		var inner = end < 0 ? "" : path[(end + ENTITIES.Length)..];
		return SCRIPTED.Any( inner.StartsWith ) ? inner : path;
	}

	// returns how late a file is merged: the base gamemode, gmod's own, addons and then other gamemodes
	private static int GetPriority( string file )
	{
		if ( file.StartsWith( $"{GAMEMODES}base/" ) )
			return 0;

		return file.StartsWith( LUA ) ? 1 : file.StartsWith( ADDONS ) ? 2 : 3;
	}

	// returns a path without the steps that lead nowhere
	private static string Clean( string path )
	{
		var parts = new List<string>();

		foreach ( var part in path.Replace( '\\', '/' ).Split( '/', StringSplitOptions.RemoveEmptyEntries ) )
		{
			if ( part == ".." && parts.Count > 0 )
				parts.RemoveAt( parts.Count - 1 );
			else if ( part is not ("." or "..") )
				parts.Add( part );
		}

		return string.Join( '/', parts );
	}

	private IEnumerable<string> GetNames( string folder )
	{
		var start = Clean( folder ) + "/";
		return places.Keys.Where( path => path.StartsWith( start, StringComparison.OrdinalIgnoreCase ) ).Select( path => path[start.Length..] ).OrderBy( name => name.ToLowerInvariant(), StringComparer.Ordinal );
	}
}
