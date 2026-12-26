using System;
using System.IO;
using System.Threading.Tasks;

// a map that came from somewhere other than the server being joined, and is the same as the server's
public sealed class MapCopy : IContentSource
{
	private const string FOLDER = "gmod";

	private readonly string path;
	private readonly string place;

	public IEnumerable<string> Files => [path];

	private MapCopy( string path, string place )
	{
		this.path = path;
		this.place = place;
	}

	// returns a map that another server sent or that was kept before, or null if no copy has this hash
	public static async Task<MapCopy> Find( string path, byte[] hash )
	{
		foreach ( var folder in DownloadCache.Folders.Prepend( FOLDER ) )
		{
			var place = $"{folder}/{path}";

			if ( FileSystem.Data.FileExists( place ) && await Matches( FileSystem.Data.ReadAllBytes( place ).ToArray(), hash ) )
				return new MapCopy( path, place );
		}

		return null;
	}

	// stores a map for every server that has the same one, returning null if its hash is another
	public static async Task<MapCopy> Keep( string path, byte[] hash, byte[] contents )
	{
		if ( !await Matches( contents, hash ) )
			return null;

		var place = $"{FOLDER}/{path}";
		FileSystem.Data.CreateDirectory( Path.GetDirectoryName( place ) );
		FileSystem.Data.WriteAllBytes( place, contents );
		return new MapCopy( path, place );
	}

	// returns true if this is the map
	public bool Contains( string path )
	{
		return path == this.path;
	}

	// returns the map's contents
	public byte[] Read( string path )
	{
		return FileSystem.Data.ReadAllBytes( place ).ToArray();
	}

	private static async Task<bool> Matches( byte[] contents, byte[] hash )
	{
		try
		{
			return (await GameTask.RunInThreadAsync( () => BspFile.GetHash( contents ) )).SequenceEqual( hash );
		}
		catch ( InvalidDataException )
		{
			return false;
		}
	}
}
