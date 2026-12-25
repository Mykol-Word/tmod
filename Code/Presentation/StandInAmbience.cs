using System;
using System.Globalization;

// makes what gmod's own places sound like: wind, water, machines and so on
public static class StandInAmbience
{
	public const string PREFIX = "stand-in/";
	private const string SOUNDSCAPES = "stand_ins/soundscapes.txt";
	private const int RATE = 22050;
	private const int SECONDS = 10;
	private const int BLEND = RATE;
	private const float LOUDEST = 0.6f;

	// sounds that are heard now and then, and not all the time
	private static readonly string[] SHORT = ["drip", "chirp"];

	private static readonly Dictionary<string, SoundFile> sounds = new();

	private static readonly Lazy<List<Soundscape>> soundscapes = new( () => FileSystem.Mounted.ReadAllText( SOUNDSCAPES )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( line => line.Split( ' ' ) )
		.Select( words => new Soundscape( words[0], words.Skip( 1 ).Select( ReadLayer ).ToList(), [] ) )
		.ToList() );

	// the soundscapes gmod has by itself, in the order servers number them
	public static IReadOnlyList<Soundscape> Soundscapes => soundscapes.Value;

	// returns one of the sounds by its name, or null if there is none
	public static SoundFile Find( string name )
	{
		if ( sounds.TryGetValue( name, out var known ) )
			return known;

		return sounds[name] = Make( name ) is { } samples ? Load( name, samples ) : null;
	}

	private static SoundscapeLayer ReadLayer( string text )
	{
		var words = text.Split( ':' );
		var volume = float.Parse( words[1], CultureInfo.InvariantCulture );
		var is_short = SHORT.Contains( words[0] );

		return new SoundscapeLayer
		{
			Waves = [PREFIX + words[0]],
			Volume = (volume, volume),
			Pitch = is_short ? (0.8f, 1.2f) : (1, 1),
			Wait = is_short ? (3, 14) : null,
			IsAnywhere = is_short
		};
	}

	private static SoundFile Load( string name, float[] samples )
	{
		var loudest = samples.Max( MathF.Abs );
		var bytes = samples.SelectMany( sample => BitConverter.GetBytes( (short)(sample / loudest * LOUDEST * short.MaxValue) ) ).ToArray();
		var sound = SoundFile.FromPcm( $"{PREFIX}{name}.wav", bytes, new SoundFile.PcmOptions { Channels = 1, Rate = RATE, Bits = 16, Loop = !SHORT.Contains( name ), LoopStart = SHORT.Contains( name ) ? -1 : 0 } );
		_ = sound.LoadAsync();
		return sound;
	}

	private static float[] Make( string name )
	{
		return name switch
		{
			"wind" => Mix( i => 0.55f + 0.25f * Wave( i, 2 ) + 0.2f * Wave( i, 5 ), Noise( 1, 60, 420 ) ),
			"room" => Noise( 2, 30, 140 ),
			"rumble" => Mix( i => 0.7f + 0.3f * Wave( i, 3 ), Noise( 3, 20, 80 ) ),
			"water" => Mix( i => 0.75f + 0.15f * Wave( i, 23 ) + 0.1f * Wave( i, 37 ), Noise( 4, 350, 2200 ) ),
			"rain" => Noise( 5, 1800, 9000 ),
			"waves" => Mix( i => 0.15f + 0.85f * MathF.Pow( 0.5f + 0.5f * Wave( i, 2 ), 3 ), Noise( 6, 120, 1100 ) ),
			"machine" => Add( Noise( 7, 80, 500 ), i => 0.12f * Wave( i, 600 ) + 0.06f * Wave( i, 1200 ) + 0.03f * Wave( i, 1800 ) ),
			"fire" => Add( Noise( 8, 60, 300 ), Crackle( 8 ) ),
			"crickets" => Mix( i => MathF.Max( 0, Wave( i, 45 ) ) * MathF.Max( 0, Wave( i, 7 ) ), Tone( 4300 ) ),
			"drip" => Sweep( 0.12f, 1, 900, 1700 ),
			"chirp" => Sweep( 0.45f, 3, 4200, 2900 ),
			_ => null
		};
	}

	// returns a wave that fits into the loop a number of times
	private static float Wave( int i, int times )
	{
		return MathF.Sin( MathF.Tau * times * i / (RATE * SECONDS) );
	}

	private static float[] Tone( float pitch )
	{
		return Enumerable.Range( 0, RATE * SECONDS ).Select( i => Wave( i, (int)(pitch * SECONDS) ) ).ToArray();
	}

	private static float[] Mix( Func<int, float> loudness, float[] samples )
	{
		return samples.Select( ( sample, i ) => sample * loudness( i ) ).ToArray();
	}

	private static float[] Add( float[] samples, Func<int, float> other )
	{
		return samples.Select( ( sample, i ) => sample + other( i ) ).ToArray();
	}

	// returns noise between two pitches, whose end runs over into its start
	private static float[] Noise( int seed, float lowest, float highest )
	{
		var random = new Random( seed );
		var length = RATE * SECONDS;
		var samples = new float[length + BLEND];
		var (up, down) = (1 - MathF.Exp( -MathF.Tau * highest / RATE ), 1 - MathF.Exp( -MathF.Tau * lowest / RATE ));
		var (first, second, slow) = (0f, 0f, 0f);

		for ( var i = 0; i < samples.Length; i++ )
		{
			first += (random.NextSingle() * 2 - 1 - first) * up;
			second += (first - second) * up;
			slow += (second - slow) * down;
			samples[i] = second - slow;
		}

		for ( var i = 0; i < BLEND; i++ )
		{
			var fraction = (float)i / BLEND;
			samples[i] = samples[i] * MathF.Sqrt( fraction ) + samples[length + i] * MathF.Sqrt( 1 - fraction );
		}

		var loudest = samples.Max( MathF.Abs );
		return samples.Take( length ).Select( sample => sample / loudest ).ToArray();
	}

	// returns short snaps at random moments
	private static Func<int, float> Crackle( int seed )
	{
		var random = new Random( seed );
		var snaps = new float[RATE * SECONDS];

		for ( var n = 0; n < SECONDS * 9; n++ )
		{
			var (start, loudness) = (random.Next( snaps.Length - RATE / 50 ), random.NextSingle());

			for ( var i = 0; i < RATE / 50; i++ )
			{
				snaps[start + i] += (random.NextSingle() * 2 - 1) * loudness * MathF.Exp( -i / 60f );
			}
		}

		return i => snaps[i];
	}

	// returns a tone that slides from one pitch to another a few times and dies away
	private static float[] Sweep( float seconds, int times, float from, float to )
	{
		var length = (int)(RATE * seconds);
		var turn = 0f;
		var samples = new float[length];

		for ( var i = 0; i < length; i++ )
		{
			var fraction = (float)i / length * times % 1;
			turn += MathF.Tau * MathX.Lerp( from, to, fraction ) / RATE;
			samples[i] = MathF.Sin( turn ) * MathF.Sin( fraction * MathF.PI ) * (1 - (float)i / length);
		}

		return samples;
	}
}
