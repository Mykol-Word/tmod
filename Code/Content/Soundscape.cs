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
}

// what a place sounds like
public sealed record Soundscape( string Name, IReadOnlyList<SoundscapeLayer> Layers, IReadOnlyList<(string Name, float Volume)> Parts )
{
	private const float NORMAL_PITCH = 100;

	// returns the soundscapes in a script, in the order servers number them
	public static List<Soundscape> ReadAll( string script )
	{
		return KeyValues.Parse( script ).Children.Where( block => block.Value is null ).Select( Read ).ToList();
	}

	private static Soundscape Read( KeyValues block )
	{
		var layers = new List<SoundscapeLayer>();
		var parts = new List<(string, float)>();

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
					parts.Add( (entry.Get( "name" ), ReadRange( entry.Get( "volume" ), 1 ).Least) );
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
			Place = int.TryParse( place, out var index ) ? index : null,
			IsAnywhere = place.Equals( "random", StringComparison.OrdinalIgnoreCase )
		};
	}

	// returns a number, or two with a comma between them, or a fallback for names of numbers
	private static (float Least, float Most) ReadRange( string text, float fallback )
	{
		var numbers = text.Split( ',' ).Select( part => float.TryParse( part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) && float.IsFinite( number ) ? number : fallback ).ToArray();
		return (numbers[0], numbers[^1]);
	}
}
