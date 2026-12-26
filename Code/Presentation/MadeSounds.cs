using System;
using System.Globalization;

// makes short and repeating sounds out of tones and noise, from what a text file says they are made up of
public static class MadeSounds
{
	public const int RATE = 22050;
	private const string RECIPES = "stand_ins/made.txt";
	private const string LOOP = "loop";
	private const float ATTACK = 0.002f;
	private const float RELEASE = 0.02f;
	private const float BLEND = 0.1f;
	private const float LOUDEST = 0.6f;
	private const float THROAT = 6;

	private sealed record Part( string Kind, float From, float To, float Loudness, float Fade, float Rate );

	private sealed record Recipe( string Name, float Seconds, bool IsLoop, List<Part> Parts );

	private static readonly Dictionary<string, SoundFile> sounds = new();

	private static readonly Lazy<Dictionary<string, Recipe>> recipes = new( () => FileSystem.Mounted.ReadAllText( RECIPES )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( Read )
		.ToDictionary( recipe => recipe.Name ) );

	// returns a sound by the name it has in the text file, or null if there is no such one
	public static SoundFile Get( string name )
	{
		if ( sounds.TryGetValue( name, out var known ) )
			return known;

		return sounds[name] = recipes.Value.TryGetValue( name, out var recipe ) ? Load( $"made/{name}", Make( recipe ), recipe.IsLoop ) : null;
	}

	// returns samples as a sound that can be played, at the loudness all made sounds have
	public static SoundFile Load( string path, float[] samples, bool is_loop )
	{
		var loudest = MathF.Max( samples.Max( MathF.Abs ), 0.001f );
		var bytes = samples.SelectMany( sample => BitConverter.GetBytes( (short)(sample / loudest * LOUDEST * short.MaxValue) ) ).ToArray();
		var sound = SoundFile.FromPcm( $"{path}.wav", bytes, new SoundFile.PcmOptions { Channels = 1, Rate = RATE, Bits = 16, Loop = is_loop, LoopStart = is_loop ? 0 : -1 } );
		_ = sound.LoadAsync();
		return sound;
	}

	private static Recipe Read( string line )
	{
		var pieces = line.Split( ',', StringSplitOptions.TrimEntries );
		var words = pieces[0].Split( ' ' );
		return new Recipe( words[0], ReadNumber( words[1] ), words.Length > 2 && words[2] == LOOP, pieces.Skip( 1 ).Select( ReadPart ).ToList() );
	}

	private static Part ReadPart( string text )
	{
		var words = text.Split( ' ' );
		return new Part( words[0], ReadNumber( words[1] ), ReadNumber( words[2] ), ReadNumber( words[3] ), ReadNumber( words[4] ), words.Length > 5 ? ReadNumber( words[5] ) : 0 );
	}

	private static float ReadNumber( string text )
	{
		return float.Parse( text, CultureInfo.InvariantCulture );
	}

	private static float[] Make( Recipe recipe )
	{
		var length = (int)(RATE * recipe.Seconds);
		var blend = recipe.IsLoop ? (int)(RATE * BLEND) : 0;
		var samples = new float[length + blend];

		for ( var n = 0; n < recipe.Parts.Count; n++ )
		{
			Add( samples, recipe, recipe.Parts[n], new Random( n + 1 ) );
		}

		// the end of a loop runs over into its start
		for ( var i = 0; i < blend; i++ )
		{
			samples[i] = MathX.Lerp( samples[length + i], samples[i], (float)i / blend );
		}

		return samples[..length];
	}

	private static void Add( float[] samples, Recipe recipe, Part part, Random random )
	{
		var made = new float[samples.Length];
		var again = part.Rate > 0 ? 1 / part.Rate : recipe.Seconds;
		var (turn, first, second, slow, place, speed) = (0f, 0f, 0f, 0f, 0f, 0f);

		for ( var i = 0; i < samples.Length; i++ )
		{
			var time = (float)i / RATE;
			var since = time % again;
			var fraction = since / again;
			var pitch = MathX.Lerp( part.From, part.To, part.Kind == "sway" ? 0.5f - 0.5f * MathF.Cos( MathF.Tau * fraction ) : fraction );
			var noise = random.NextSingle() * 2 - 1;

			if ( part.Kind == "growl" )
				pitch *= 1 + 0.25f * noise;

			turn = (turn + pitch / RATE) % 1;

			switch ( part.Kind )
			{
				case "tone" or "sway":
					made[i] = MathF.Sin( MathF.Tau * turn );
					break;
				case "buzz":
					made[i] = 1 - 2 * turn;
					break;
				case "noise":
					first += (noise - first) * Follow( part.To );
					second += (first - second) * Follow( part.To );
					slow += (second - slow) * Follow( part.From );
					made[i] = second - slow;
					break;
				case "rush":
					made[i] = Ring( ref place, ref speed, noise, pitch, pitch * 0.2f );
					break;
				case "growl":
					made[i] = Ring( ref place, ref speed, 1 - 2 * turn + noise * 0.3f, pitch * THROAT, pitch * 1.5f );
					break;
			}

			made[i] *= GetLoudness( recipe, part, time, since );
		}

		var loudest = MathF.Max( made.Max( MathF.Abs ), 0.001f );

		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] += made[i] / loudest * part.Loudness;
		}
	}

	// returns how loud a part is, where what starts again in a sound that ends gets quieter every time
	private static float GetLoudness( Recipe recipe, Part part, float time, float since )
	{
		var loudness = part.Fade switch
		{
			> 0 => MathF.Min( since / ATTACK, 1 ) * MathF.Exp( -since / part.Fade ),
			< 0 => 1 - MathF.Exp( since / part.Fade ),
			_ => 1
		};

		if ( recipe.IsLoop )
			return loudness;

		if ( part.Rate > 0 )
			loudness *= 1 - 0.8f * time / recipe.Seconds;

		return loudness * Math.Clamp( (recipe.Seconds - time) / RELEASE, 0, 1 );
	}

	// returns how much of the way to a new sample something goes that only follows up to a pitch
	private static float Follow( float pitch )
	{
		return 1 - MathF.Exp( -MathF.Tau * pitch / RATE );
	}

	// returns what something sounds like that rings at a pitch, for as short as its width is large
	private static float Ring( ref float place, ref float speed, float push, float pitch, float width )
	{
		var stiffness = MathF.Tau * MathF.Min( pitch, RATE / 5f ) / RATE;
		speed += (push - place) * stiffness * stiffness - speed * MathF.Min( MathF.Tau * width / RATE, 0.9f );
		return place += speed;
	}
}
