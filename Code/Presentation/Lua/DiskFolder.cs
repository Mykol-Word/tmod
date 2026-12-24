using System;

// a folder of the game's own storage, which nothing given to it can lead out of
public sealed class DiskFolder : IDataFolder
{
	private readonly string root;

	public DiskFolder( string root )
	{
		this.root = root;
		FileSystem.Data.CreateDirectory( root );
	}

	public byte[] Read( string path )
	{
		return FileSystem.Data.FileExists( Locate( path ) ) ? FileSystem.Data.ReadAllBytes( Locate( path ) ).ToArray() : null;
	}

	public void Write( string path, byte[] contents )
	{
		FileSystem.Data.WriteAllBytes( Locate( path ), contents );
	}

	public void Delete( string path )
	{
		if ( FileSystem.Data.FileExists( Locate( path ) ) )
			FileSystem.Data.DeleteFile( Locate( path ) );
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

	// always gives 0, since games are not told when a file was written
	public long GetTime( string path )
	{
		return 0;
	}

	public long GetSize( string path )
	{
		return FileSystem.Data.FileExists( Locate( path ) ) ? FileSystem.Data.FileSize( Locate( path ) ) : 0;
	}

	private string Locate( string path )
	{
		return path.Length > 0 ? $"{root}/{ContentPath.Clean( path )}" : root;
	}
}
