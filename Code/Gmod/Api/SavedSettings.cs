using System;

// the console variables whose values are kept, as the player last left them
public sealed class SavedSettings
{
	private const string FILE = "convars.txt";

	private readonly IDataFolder folder;
	private readonly Dictionary<string, string> values = new( StringComparer.OrdinalIgnoreCase );

	public SavedSettings( IDataFolder folder )
	{
		this.folder = folder;

		foreach ( var line in (folder.ReadText( FILE ) ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.TrimEnd( '\r' ).Split( ' ', 2 );
			values[parts[0]] = parts.Length > 1 ? parts[1] : "";
		}
	}

	// returns the text of a setting, or null if it was never changed
	public string Find( string name )
	{
		return values.GetValueOrDefault( name );
	}

	// changes a setting and keeps it
	public void Set( string name, string text )
	{
		values[name] = text.Replace( '\n', ' ' );
		folder.WriteText( FILE, string.Join( '\n', values.Select( pair => $"{pair.Key} {pair.Value}" ) ) );
	}
}
