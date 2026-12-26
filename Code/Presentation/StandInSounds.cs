using System;
using System.Globalization;

// picks shipped sounds to play in place of gmod's
public static class StandInSounds
{
	private const string SOUNDS = "stand_ins/sounds.txt";
	private const string SILENT = "none";
	private const string MADE = "made/";
	private const string PLACE = "place/";
	private const float VARIETY = 0.04f;

	private sealed record Match( string[] Words, string Sound, float Volume, float Pitch );

	private static readonly Lazy<List<Match>> table = new( () => FileSystem.Mounted.ReadAllText( SOUNDS )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( line => line.Split( ' ' ) )
		.Select( part => new Match( part[0].Split( '*' ), part[1], ReadNumber( part, 2 ), ReadNumber( part, 3 ) ) )
		.ToList() );

	// returns true if something is known about a sound, even if only that it is better left out
	public static bool Has( string path )
	{
		return Find( path ) is not null;
	}

	// plays what stands in for a sound, returning null if that is nothing
	public static SoundHandle Play( string path )
	{
		if ( Find( path ) is not { } match || match.Sound == SILENT )
			return null;

		var handle = Open( match.Sound, path );

		if ( handle.IsValid() )
		{
			handle.Volume *= match.Volume;
			handle.Pitch *= match.Pitch;
		}

		return handle;
	}

	private static SoundHandle Open( string sound, string path )
	{
		if ( sound.StartsWith( StandInSpeech.PREFIX ) )
			return Sound.PlayFile( StandInSpeech.Find( sound[StandInSpeech.PREFIX.Length..], path ) );

		if ( sound.StartsWith( PLACE ) )
			return Sound.PlayFile( StandInAmbience.Get( sound[PLACE.Length..] ) );

		if ( !sound.StartsWith( MADE ) )
			return Sound.Play( sound );

		// what is made here is the same every time otherwise
		var handle = Sound.PlayFile( MadeSounds.Get( sound[MADE.Length..] ) );
		handle.Pitch *= 1 + Game.Random.Float( -VARIETY, VARIETY );
		return handle;
	}

	private static float ReadNumber( string[] parts, int index )
	{
		return parts.Length > index ? float.Parse( parts[index], CultureInfo.InvariantCulture ) : 1;
	}

	private static Match Find( string path )
	{
		return table.Value.Find( match => Contains( path, match.Words ) );
	}

	// returns true if words come after each other in a path
	private static bool Contains( string path, string[] words )
	{
		var start = 0;

		foreach ( var word in words )
		{
			var found = path.IndexOf( word, start, StringComparison.OrdinalIgnoreCase );

			if ( found < 0 )
				return false;

			start = found + word.Length;
		}

		return true;
	}
}
