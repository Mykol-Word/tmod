using System;
using System.Globalization;

// picks shipped sounds to play in place of gmod's
public static class StandInSounds
{
	private const string SOUNDS = "stand_ins/sounds.txt";
	private const string SILENT = "none";

	private sealed record Match( string Word, string Sound, float Volume );

	private static readonly Lazy<List<Match>> matches = new( () => FileSystem.Mounted.ReadAllText( SOUNDS )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( line => line.Split( ' ' ) )
		.Select( part => new Match( part[0], part[1], part.Length > 2 ? float.Parse( part[2], CultureInfo.InvariantCulture ) : 1 ) )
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

		var handle = match.Sound.StartsWith( StandInSpeech.PREFIX ) ? Sound.PlayFile( StandInSpeech.Find( match.Sound[StandInSpeech.PREFIX.Length..], path ) ) : Sound.Play( match.Sound );

		if ( handle.IsValid() )
			handle.Volume *= match.Volume;

		return handle;
	}

	private static Match Find( string path )
	{
		return matches.Value.Find( match => path.Contains( match.Word, StringComparison.OrdinalIgnoreCase ) );
	}
}
