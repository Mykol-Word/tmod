// files downloaded from one server, kept apart so servers cannot replace each other's
public sealed class DownloadCache : IContentSource
{
	private const string ROOT = "gmod/downloads";

	private readonly string folder;

	// where the files of each server are
	public static IEnumerable<string> Folders => FileSystem.Data.DirectoryExists( ROOT ) ? FileSystem.Data.FindDirectory( ROOT ).Select( name => $"{ROOT}/{name}" ) : [];

	public IEnumerable<string> Files => FileSystem.Data.DirectoryExists( folder ) ? FileSystem.Data.FindFile( folder, "*", true ) : Enumerable.Empty<string>();

	public DownloadCache( string address )
	{
		folder = $"{ROOT}/{ContentPath.Clean( address.Replace( ':', '_' ) )}";
	}

	// returns true if the file was downloaded before
	public bool Contains( string path )
	{
		return FileSystem.Data.FileExists( Locate( path ) );
	}

	// stores a downloaded file
	public void Save( string path, byte[] contents )
	{
		var target = Locate( path );
		FileSystem.Data.CreateDirectory( System.IO.Path.GetDirectoryName( target ) );
		FileSystem.Data.WriteAllBytes( target, contents );
	}

	// returns a downloaded file, throwing if there is none
	public byte[] Read( string path )
	{
		return FileSystem.Data.ReadAllBytes( Locate( path ) ).ToArray();
	}

	// returns where a server's file is kept
	private string Locate( string path )
	{
		return $"{folder}/{ContentPath.Clean( path )}";
	}
}
