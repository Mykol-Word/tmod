using System;

// what gmod's menu lists maps under, by the game or gamemode they are for
public sealed class MapCategories
{
	public const string OTHER = "Other";
	private const string HIDDEN = "-";

	private readonly Dictionary<string, string> names = new( StringComparer.OrdinalIgnoreCase );
	private readonly List<(string Pattern, string Category)> patterns = new();

	// reads lines of a name or the start of one and its category
	public MapCategories( string text )
	{
		foreach ( var line in text.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ) )
		{
			var end = line.IndexOf( ' ' );
			names[line[..end]] = line[(end + 1)..];
		}
	}

	// lists maps a gamemode is made for under its title
	public void Add( GamemodeFile gamemode )
	{
		patterns.AddRange( gamemode.Maps.Select( pattern => (pattern, gamemode.Title) ) );
	}

	// returns the category of a map, or null if it is not one to play on
	public string Find( string map )
	{
		var start = map[..(map.IndexOf( '_' ) + 1)];

		if ( names.TryGetValue( map, out var category ) || start.Length > 0 && names.TryGetValue( start, out category ) || names.TryGetValue( map.TrimEnd( "0123456789".ToCharArray() ), out category ) )
			return category == HIDDEN ? null : category;

		return patterns.Find( entry => IsMatch( map, entry.Pattern ) ).Category ?? OTHER;
	}

	// returns true if a map fits a pattern of lua's, of which gamemodes only use the mark for the start and escaped letters
	private static bool IsMatch( string map, string pattern )
	{
		var plain = pattern.TrimStart( '^' ).Replace( "%", "" );
		return pattern.StartsWith( '^' ) ? map.StartsWith( plain, StringComparison.OrdinalIgnoreCase ) : map.Contains( plain, StringComparison.OrdinalIgnoreCase );
	}
}
