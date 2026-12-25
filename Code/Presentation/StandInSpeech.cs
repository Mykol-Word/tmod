using System;

// makes voices that speak without words, as the lines of gmod's characters are not here
public static class StandInSpeech
{
	// marks sounds that are made here in the table of sounds, before whose voice it is
	public const string PREFIX = "speech/";
	private const string SENTENCES = "stand_ins/sentences.txt";
	private const int RATE = 22050;
	private const int VARIANTS = 6;
	private const float LOUDEST = 0.5f;

	// how high a voice is and how fast it speaks, and whether it comes over a radio
	private sealed record Voice( float Pitch, float Syllable, float Mouth, bool IsRadio );

	private sealed record Run( int Count, string Start );

	private static readonly Dictionary<string, Voice> voices = new()
	{
		["male"] = new( 115, 0.17f, 1, false ),
		["female"] = new( 205, 0.16f, 1.18f, false ),
		["vortigaunt"] = new( 72, 0.24f, 0.8f, false ),
		["suit"] = new( 180, 0.2f, 1.1f, true ),
		["soldier"] = new( 95, 0.15f, 0.9f, true ),
		["police"] = new( 110, 0.16f, 0.95f, true )
	};

	// where a mouth lets sound through for a few vowels
	private static readonly (float Low, float High)[] VOWELS = [(730, 1090), (270, 2290), (300, 870), (530, 1840), (570, 840), (440, 1020)];

	private static readonly Dictionary<(string, int), SoundFile> sounds = new();

	private static readonly Lazy<List<Run>> sentences = new( () => FileSystem.Mounted.ReadAllText( SENTENCES )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( line => line.Split( ' ' ) )
		.Select( words => new Run( int.Parse( words[0] ), words[1] ) )
		.ToList() );

	// returns the path of one of gmod's sentences by its number, or null if there is no such one
	public static string FindSentence( int number )
	{
		var left = number;

		foreach ( var run in sentences.Value )
		{
			if ( left < run.Count )
				return $"sentence/{run.Start}{number}";

			left -= run.Count;
		}

		return null;
	}

	// returns a voice saying something, which is the same every time for the same line, or null if nobody is called that
	public static SoundFile Find( string speaker, string line )
	{
		if ( !voices.TryGetValue( speaker, out var voice ) )
			return null;

		var variant = (int)(Crc32.Compute( System.Text.Encoding.UTF8.GetBytes( line ) ) % VARIANTS);

		if ( !sounds.TryGetValue( (speaker, variant), out var sound ) )
		{
			var bytes = Speak( voice, variant ).SelectMany( sample => BitConverter.GetBytes( (short)(sample * short.MaxValue) ) ).ToArray();
			sounds[(speaker, variant)] = sound = SoundFile.FromPcm( $"{PREFIX}{speaker}{variant}.wav", bytes, new SoundFile.PcmOptions { Channels = 1, Rate = RATE, Bits = 16, LoopStart = -1 } );
			_ = sound.LoadAsync();
		}

		return sound;
	}

	private static float[] Speak( Voice voice, int variant )
	{
		var random = new Random( variant + (int)voice.Pitch * VARIANTS );
		var samples = new List<float>();
		var turn = 0f;
		var count = random.Next( 4, 10 );
		var (low, low_speed, high, high_speed) = (0f, 0f, 0f, 0f);

		for ( var n = 0; n < count; n++ )
		{
			var vowel = VOWELS[random.Next( VOWELS.Length )];
			var length = (int)(RATE * voice.Syllable * (0.7f + random.NextSingle() * 0.7f));
			var pitch = voice.Pitch * (1.12f - 0.25f * n / count + random.NextSingle() * 0.12f);
			var breath = random.NextSingle() * 0.25f;

			for ( var i = 0; i < length; i++ )
			{
				var fraction = (float)i / length;
				turn = (turn + pitch * (1 - 0.08f * fraction) / RATE) % 1;
				var throat = (turn < 0.35f ? 1 - turn / 0.35f : 0) - 0.18f + (random.NextSingle() - 0.5f) * (fraction < 0.12f ? breath * 4 : 0.05f);
				Ring( ref low, ref low_speed, throat, vowel.Low * voice.Mouth, 90 );
				Ring( ref high, ref high_speed, throat, vowel.High * voice.Mouth, 130 );
				samples.Add( (low + high * 0.6f) * MathF.Pow( MathF.Sin( fraction * MathF.PI ), 0.6f ) );
			}

			// words end now and then
			if ( random.Next( 3 ) == 0 )
				samples.AddRange( new float[(int)(RATE * 0.06f)] );
		}

		var spoken = voice.IsRadio ? PassRadio( samples, random ) : samples;
		var loudest = MathF.Max( spoken.Max( MathF.Abs ), 0.001f );
		return spoken.Select( sample => sample / loudest * LOUDEST ).ToArray();
	}

	// lets something ring at a pitch, for as short as its width is large
	private static void Ring( ref float place, ref float speed, float push, float pitch, float width )
	{
		var stiffness = MathF.Tau * pitch / RATE;
		speed += (push - place) * stiffness * stiffness - speed * MathF.Tau * width / RATE;
		place += speed;
	}

	// returns speech as a small speaker plays it, between two bursts of noise
	private static List<float> PassRadio( List<float> samples, Random random )
	{
		var burst = RATE / 14;
		var loudest = samples.Max( MathF.Abs );
		var heard = new List<float>();
		var slow = 0f;

		for ( var i = -burst; i < samples.Count + burst; i++ )
		{
			var is_speech = i >= 0 && i < samples.Count;
			var noise = (random.NextSingle() * 2 - 1) * (is_speech ? 0.04f : 0.3f);
			var sample = (is_speech ? samples[i] / loudest : 0) + noise;
			slow += (sample - slow) * 0.11f;
			heard.Add( Math.Clamp( (sample - slow) * 3, -1, 1 ) );
		}

		return heard;
	}
}
