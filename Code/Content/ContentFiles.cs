using System;

// every file the server has given this client, whichever addon it came in
public sealed class ContentFiles : IDisposable
{
	// replaced as a whole, since files are read on several threads
	private IContentSource[] sources = [];

	public IReadOnlyList<IContentSource> Sources => sources;

	// raised when there are files that were not here before
	public event Action OnAdded;

	// adds files that are only used where no earlier source has them
	public void Add( IContentSource source )
	{
		sources = [.. sources, source];
		OnAdded?.Invoke();
	}

	// adds files that are used before those of every other source
	public void AddFirst( IContentSource source )
	{
		sources = [source, .. sources];
		OnAdded?.Invoke();
	}

	// closes the files of every source
	public void Dispose()
	{
		foreach ( var source in sources.OfType<IDisposable>() )
		{
			source.Dispose();
		}
	}

	// returns true if any source has a file
	public bool Contains( string path )
	{
		return TryClean( path, out var clean ) && sources.Any( source => source.Contains( clean ) );
	}

	// returns a file's contents, or null if nothing provides it
	public byte[] Read( string path )
	{
		return TryClean( path, out var clean ) ? sources.FirstOrDefault( source => source.Contains( clean ) )?.Read( clean ) : null;
	}

	// returns the names of what is directly in a folder, where those of folders end with a slash
	public IEnumerable<string> GetNames( string folder )
	{
		var start = folder.Length > 0 ? folder.ToLowerInvariant() + "/" : "";
		return sources.SelectMany( source => source.Files ).Where( path => path.StartsWith( start, StringComparison.OrdinalIgnoreCase ) ).Select( path =>
		{
			var end = path.IndexOf( '/', start.Length );
			return end < 0 ? path[start.Length..] : path[start.Length..(end + 1)];
		} ).Distinct( StringComparer.OrdinalIgnoreCase );
	}

	// returns false for paths that no file can have
	private static bool TryClean( string path, out string clean )
	{
		clean = "";

		try
		{
			clean = ContentPath.Clean( path );
			return true;
		}
		catch ( ArgumentException )
		{
			return false;
		}
	}
}
