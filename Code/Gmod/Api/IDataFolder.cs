using System;
using System.Text;

// a place to keep files in, whose paths are clean, lowercase and relative
public interface IDataFolder
{
	// returns a file's contents, or null if there is none
	byte[] Read( string path );
	void Write( string path, byte[] contents );
	void Delete( string path );
	void MakeFolder( string path );
	bool HasFolder( string path );
	bool HasFile( string path );

	// returns the names of what is directly in a folder
	IEnumerable<string> GetFiles( string folder );
	IEnumerable<string> GetFolders( string folder );

	// returns when a file was last written, in seconds since 1970, or 0
	long GetTime( string path );
	long GetSize( string path );

	string ReadText( string path )
	{
		return Read( path ) is { } contents ? Encoding.UTF8.GetString( contents ) : null;
	}

	void WriteText( string path, string text )
	{
		Write( path, Encoding.UTF8.GetBytes( text ) );
	}
}

// files that are forgotten once the game ends
public sealed class MemoryFolder : IDataFolder
{
	private readonly Dictionary<string, (byte[] Contents, long Time)> files = new();
	private readonly HashSet<string> folders = new() { "" };

	public bool HasFile( string path )
	{
		return files.ContainsKey( path );
	}

	public byte[] Read( string path )
	{
		return files.TryGetValue( path, out var file ) ? file.Contents : null;
	}

	public void Write( string path, byte[] contents )
	{
		files[path] = (contents, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
	}

	public void Delete( string path )
	{
		files.Remove( path );
		folders.Remove( path );
	}

	public void MakeFolder( string path )
	{
		for ( var end = path.Length; end > 0; end = path.LastIndexOf( '/', end - 1 ) )
		{
			folders.Add( path[..end] );
		}
	}

	public bool HasFolder( string path )
	{
		return folders.Contains( path );
	}

	public IEnumerable<string> GetFiles( string folder )
	{
		return GetNames( files.Keys, folder );
	}

	public IEnumerable<string> GetFolders( string folder )
	{
		return GetNames( folders, folder );
	}

	public long GetTime( string path )
	{
		return files.TryGetValue( path, out var file ) ? file.Time : 0;
	}

	public long GetSize( string path )
	{
		return files.TryGetValue( path, out var file ) ? file.Contents.Length : 0;
	}

	private static IEnumerable<string> GetNames( IEnumerable<string> paths, string folder )
	{
		var start = folder.Length > 0 ? folder + "/" : "";
		return paths.Where( path => path.Length > start.Length && path.StartsWith( start ) && path.IndexOf( '/', start.Length ) < 0 ).Select( path => path[start.Length..] );
	}
}
