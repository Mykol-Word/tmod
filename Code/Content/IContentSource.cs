// somewhere gmod files can come from, like an addon or a map
public interface IContentSource
{
	// the clean paths of every file
	IEnumerable<string> Files { get; }

	// returns true if there is a file at this clean path
	bool Contains( string path );

	// returns the contents of a file that is there
	byte[] Read( string path );
}
