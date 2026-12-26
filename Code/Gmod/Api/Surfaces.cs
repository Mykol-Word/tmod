using System;

// what gmod knows of one thing that surfaces are made of, where the letter is how scripts tell the main ones apart
public sealed record SurfaceKind( int Index, string Name, int Letter, IReadOnlyDictionary<string, string> Facts )
{
	public string Bullet => Facts.GetValueOrDefault( "bulletImpactSound", "" );

	// returns the name of the sound of a foot on it
	public string GetStep( bool is_right )
	{
		return Facts.GetValueOrDefault( is_right ? "stepRightSound" : "stepLeftSound", "" );
	}
}

// everything that gmod's surfaces can be made of, by number and name
public sealed class Surfaces
{
	public const string FLESH = "flesh";
	private const string NAME = "name";
	private const string LETTER = "material";
	private const string EMPTY = "-";

	private readonly List<SurfaceKind> kinds = new();
	private readonly Dictionary<string, SurfaceKind> names = new( StringComparer.OrdinalIgnoreCase );

	public int Count => kinds.Count;

	// returns one by its number, or null
	public SurfaceKind this[int index] => index >= 0 && index < kinds.Count ? kinds[index] : null;

	// takes in a line of what is known of each, then one for every kind, and an empty text for none
	public Surfaces( string text = "" )
	{
		var lines = text.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries );
		var keys = lines.Length > 0 ? lines[0].Split( ' ' ) : [];

		foreach ( var line in lines.Skip( 1 ) )
		{
			var facts = keys.Zip( line.Split( ' ' ) ).ToDictionary( pair => pair.First, pair => pair.Second == EMPTY ? "" : pair.Second );
			var kind = new SurfaceKind( kinds.Count, facts[NAME], int.Parse( facts[LETTER] ), facts );
			kinds.Add( kind );
			names[kind.Name] = kind;
		}
	}

	// returns one by its name, or null
	public SurfaceKind Find( string name )
	{
		return names.GetValueOrDefault( name );
	}
}
