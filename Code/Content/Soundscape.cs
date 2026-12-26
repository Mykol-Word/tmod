using System;
using System.Globalization;

// one sound of a place: either there all the time, or now and then if it has a wait
public sealed record SoundscapeLayer
{
	public IReadOnlyList<string> Waves { get; init; } = [];
	public (float Least, float Most) Volume { get; init; } = (1, 1);
	public (float Least, float Most) Pitch { get; init; } = (1, 1);

	// how many seconds are between its sounds, or null if it goes on and on
	public (float Least, float Most)? Wait { get; init; }

	// which of the map's places for sounds it comes from, or null if it is all around
	public int? Place { get; init; }

	// true if it comes from somewhere else every time
	public bool IsAnywhere { get; init; }

	// how far it carries if it comes from somewhere
	public int Level { get; init; } = Soundscape.NORMAL_LEVEL;
}

// a soundscape that is part of another, with what its places for sounds are moved by and the ones everything in it, or what has no place, comes from
public sealed record SoundscapePart( string Name, (float Least, float Most) Volume, int Start, int? Place, int? AmbientPlace );

// what a place sounds like
public sealed record Soundscape( string Name, IReadOnlyList<SoundscapeLayer> Layers, IReadOnlyList<SoundscapePart> Parts )
{
	public const int NORMAL_LEVEL = 75;
	private const float NORMAL_PITCH = 100;
	private const string LEVEL_PREFIX = "SNDLVL_";

	// returns the soundscapes in a script, in the order servers number them
	public static List<Soundscape> ReadAll( string script )
	{
		return KeyValues.Parse( script ).Children.Where( block => block.Value is null ).Select( Read ).ToList();
	}

	private static Soundscape Read( KeyValues block )
	{
		var layers = new List<SoundscapeLayer>();
		var parts = new List<SoundscapePart>();

		foreach ( var entry in block.Children )
		{
			switch ( entry.Name.ToLowerInvariant() )
			{
				case "playlooping":
					layers.Add( ReadLayer( entry, [entry.Get( "wave" )] ) );
					break;
				case "playrandom":
					var waves = entry.Find( "rndwave" )?.Children.Select( wave => wave.Value ?? "" ).ToList() ?? [];
					layers.Add( ReadLayer( entry, waves ) with { Wait = ReadRange( entry.Get( "time" ), 10 ) } );
					break;
				case "playsoundscape":
					parts.Add( new SoundscapePart( entry.Get( "name" ), ReadRange( entry.Get( "volume" ), 1 ), ReadPlace( entry, "position" ) ?? 0, ReadPlace( entry, "positionoverride" ), ReadPlace( entry, "ambientpositionoverride" ) ) );
					break;
			}
		}

		return new Soundscape( block.Name, layers, parts );
	}

	private static SoundscapeLayer ReadLayer( KeyValues entry, IReadOnlyList<string> waves )
	{
		var pitch = ReadRange( entry.Get( "pitch" ), NORMAL_PITCH );
		var place = entry.Get( "position" );

		return new SoundscapeLayer
		{
			Waves = waves.Where( wave => wave != "" ).ToList(),
			Volume = ReadRange( entry.Get( "volume" ), 1 ),
			Pitch = (pitch.Least / NORMAL_PITCH, pitch.Most / NORMAL_PITCH),
			Place = ReadPlace( entry, "position" ),
			IsAnywhere = place.Equals( "random", StringComparison.OrdinalIgnoreCase ),
			Level = ReadLevel( entry )
		};
	}

	private static int? ReadPlace( KeyValues entry, string name )
	{
		return int.TryParse( entry.Get( name ), out var place ) ? place : null;
	}

	// returns how far a sound carries, which older scripts give as how fast it fades
	private static int ReadLevel( KeyValues entry )
	{
		if ( float.TryParse( entry.Get( "attenuation" ), NumberStyles.Float, CultureInfo.InvariantCulture, out var fading ) && fading > 0 )
			return (int)(50 + 20 / fading);

		var text = entry.Get( "soundlevel" );
		var digits = text.StartsWith( LEVEL_PREFIX, StringComparison.OrdinalIgnoreCase ) ? text[LEVEL_PREFIX.Length..].Replace( "dB", "", StringComparison.OrdinalIgnoreCase ) : text;
		return (int)ReadRange( digits, NORMAL_LEVEL ).Least;
	}

	// returns a number, or two with a comma between them, or a fallback for names of numbers
	private static (float Least, float Most) ReadRange( string text, float fallback )
	{
		var numbers = text.Split( ',' ).Select( part => float.TryParse( part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) && float.IsFinite( number ) ? number : fallback ).ToArray();
		return (numbers[0], numbers[^1]);
	}
}
