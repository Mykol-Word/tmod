using System;

// turns file names from servers into ones that are safe to use
public static class ContentPath
{
	private const int MAX_LENGTH = 260;

	// returns a lower case path with forward slashes, throwing if it could leave its folder
	public static string Clean( string path )
	{
		var clean = path.Replace( '\\', '/' ).ToLowerInvariant();

		if ( clean.Length is 0 or > MAX_LENGTH || clean.Any( letter => letter < ' ' || ":*?\"<>|".Contains( letter ) ) )
			throw new ArgumentException( $"unsafe path {path}" );

		if ( clean.Split( '/' ).Any( part => part.Length == 0 || part.EndsWith( '.' ) || part.EndsWith( ' ' ) ) )
			throw new ArgumentException( $"unsafe path {path}" );

		return clean;
	}
}
