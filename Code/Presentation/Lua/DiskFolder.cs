using System;

// a folder of the game's own storage, which nothing given to it can lead out of
public sealed class DiskFolder : IDataFolder
{
	// what files from before their times were kept have
	private const long UNKNOWN_TIME = 1;

	private readonly string root;

	// when each file was written, which the engine does not tell games
	private readonly Dictionary<string, long> times;

	public DiskFolder( string root )
	{
		this.root = root;
		FileSystem.Data.CreateDirectory( root );
		times = FileSystem.Data.ReadJsonOrDefault( TimesFile, new Dictionary<string, long>() );
	}

	private string TimesFile => $"{root}.times.json";

	public bool HasFile( string path )
	{
		return FileSystem.Data.FileExists( Locate( path ) );
	}

	public byte[] Read( string path )
	{
		return HasFile( path ) ? FileSystem.Data.ReadAllBytes( Locate( path ) ).ToArray() : null;
	}

	public void Write( string path, byte[] contents )
	{
		FileSystem.Data.WriteAllBytes( Locate( path ), contents );
		times[path] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		FileSystem.Data.WriteJson( TimesFile, times );
	}

	public void Delete( string path )
	{
		if ( HasFile( path ) )
		{
			FileSystem.Data.DeleteFile( Locate( path ) );
			times.Remove( path );
			FileSystem.Data.WriteJson( TimesFile, times );
		}
		else if ( HasFolder( path ) && !GetFiles( path ).Any() && !GetFolders( path ).Any() )
			FileSystem.Data.DeleteDirectory( Locate( path ) );
	}

	public void MakeFolder( string path )
	{
		FileSystem.Data.CreateDirectory( Locate( path ) );
	}

	public bool HasFolder( string path )
	{
		return FileSystem.Data.DirectoryExists( Locate( path ) );
	}

	public IEnumerable<string> GetFiles( string folder )
	{
		return HasFolder( folder ) ? FileSystem.Data.FindFile( Locate( folder ) ) : Enumerable.Empty<string>();
	}

	public IEnumerable<string> GetFolders( string folder )
	{
		return HasFolder( folder ) ? FileSystem.Data.FindDirectory( Locate( folder ) ) : Enumerable.Empty<string>();
	}

	public long GetTime( string path )
	{
		return HasFile( path ) ? times.GetValueOrDefault( path, UNKNOWN_TIME ) : 0;
	}

	public long GetSize( string path )
	{
		return HasFile( path ) ? FileSystem.Data.FileSize( Locate( path ) ) : 0;
	}

	private string Locate( string path )
	{
		return path.Length > 0 ? $"{root}/{ContentPath.Clean( path )}" : root;
	}
}
