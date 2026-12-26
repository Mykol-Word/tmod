// files that have been read already, by their clean paths
public sealed class MemoryFiles : IContentSource
{
	private readonly Dictionary<string, byte[]> files = new();

	public IEnumerable<string> Files
	{
		get
		{
			lock ( files )
			{
				return files.Keys.ToArray();
			}
		}
	}

	// keeps a file under its clean path
	public void Add( string path, byte[] contents )
	{
		lock ( files )
		{
			files[path] = contents;
		}
	}

	// returns true if there is a file at this clean path
	public bool Contains( string path )
	{
		lock ( files )
		{
			return files.ContainsKey( path );
		}
	}

	// returns the contents of a file that is there
	public byte[] Read( string path )
	{
		lock ( files )
		{
			return files[path];
		}
	}
}
