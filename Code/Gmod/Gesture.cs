using System;
using System.Globalization;

// how one part of a body moves in a gesture: its keys, and how many seconds they take before they repeat, or 0
public sealed record GestureTrack( string Part, float Period, List<(float Time, float[] Values, string Facing)> Keys );

// a movement of the hands, head and body for one of gmod's activities
public sealed class Gesture
{
	private const string HOLD = "hold";
	private const float REPEAT_START = 0.45f;

	public string Name { get; private init; }
	public float Seconds { get; private init; }

	// true if it stays in its last pose for as long as it is asked for
	public bool Holds { get; private init; }

	public IReadOnlyList<GestureTrack> Tracks { get; private init; }

	// returns the gestures of a text with one on each line, by the names of their activities
	public static Dictionary<string, Gesture> ReadAll( string text )
	{
		return text.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
			.Where( line => !line.StartsWith( '#' ) )
			.Select( line => Read( line.Split( ' ' ) ) )
			.ToDictionary( gesture => gesture.Name );
	}

	private static Gesture Read( string[] words )
	{
		var tracks = new List<GestureTrack>();
		var holds = words[2] == HOLD;

		foreach ( var word in words.Skip( holds ? 3 : 2 ) )
		{
			var parts = word.Split( ':' );

			if ( parts.Length == 1 )
			{
				var name = word.Split( '/' );
				tracks.Add( new GestureTrack( name[0], name.Length > 1 ? ReadNumber( name[1] ) : 0, [] ) );
				continue;
			}

			var values = parts[1].Split( ',' );
			tracks[^1].Keys.Add( (ReadNumber( parts[0] ), values.Take( 3 ).Select( ReadNumber ).ToArray(), values.ElementAtOrDefault( 3 )) );
		}

		return new Gesture { Name = words[0], Seconds = ReadNumber( words[1] ), Holds = holds, Tracks = tracks };
	}

	// returns the two keys a part is between at a time, how far it is from the first to the second, and how much it is in the gesture at all, from 0 to 1
	public (int From, int To, float Share, float Weight) Find( GestureTrack track, float time )
	{
		var keys = track.Keys;
		var start = track.Period > 0 ? MathF.Min( REPEAT_START, Seconds / 4 ) : keys[0].Time;
		var end = track.Period > 0 ? Seconds - start : keys[^1].Time;
		var weight = time < start ? time / start : time > end ? (Seconds - time) / MathF.Max( Seconds - end, 0.01f ) : 1;

		if ( track.Period > 0 )
			time = time < start ? 0 : (time - start) % track.Period;

		var next = 0;

		while ( next < keys.Count && keys[next].Time <= time )
		{
			next++;
		}

		var from = Math.Max( 0, next - 1 );
		var to = next < keys.Count ? next : track.Period > 0 ? 0 : from;
		var length = (to < from ? track.Period : 0) + keys[to].Time - keys[from].Time;
		return (from, to, length <= 0 ? 0 : Smooth( (time - keys[from].Time) / length ), Smooth( weight ));
	}

	private static float Smooth( float share )
	{
		share = Math.Clamp( share, 0, 1 );
		return share * share * (3 - 2 * share);
	}

	private static float ReadNumber( string text )
	{
		return float.Parse( text, CultureInfo.InvariantCulture );
	}
}
