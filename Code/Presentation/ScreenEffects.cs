using System;

// how the server shakes, colours and writes on the player's screen
public sealed class ScreenEffects
{
	private const float ROLL_REACH = 0.25f;

	// how explosions shake, which is how gmod's grenades do
	private const float BLAST_AMPLITUDE = 25;
	private const float BLAST_FREQUENCY = 150;
	private const float BLAST_SECONDS = 1;
	private const float BLAST_REACH = 750;
	private const float SAME_BLAST = 0.2f;

	private sealed class Shake
	{
		public bool IsOwn;
		public ViewShake Source;
		public float Amplitude;
		public float Frequency;
		public float End;
		public float NextJolt;
		public Vector3 Offset;
		public float Roll;
	}

	private readonly List<Shake> shakes = new();
	private readonly List<(ScreenFade Fade, float Start)> fades = new();
	private readonly Dictionary<int, (HudText Text, float Start)> texts = new();

	// where the shakes put the view, relative to its own direction
	public Vector3 Offset { get; private set; }
	public float Roll { get; private set; }

	public IEnumerable<HudText> Texts => texts.Values.Select( entry => entry.Text );

	// starts, changes or stops shaking
	public void Add( ViewShake shake )
	{
		if ( shake.Command == ShakeCommand.Start && shake is { Duration: > 0, Frequency: > 0 } )
		{
			// the server may shake for an explosion that was seen already
			shakes.RemoveAll( other => other.IsOwn && other.End - other.Source.Duration > RealTime.Now - SAME_BLAST );
			shakes.Add( Start( shake ) );
		}
		else if ( shake.Command == ShakeCommand.Stop )
			shakes.Clear();
		else if ( shake.Command == ShakeCommand.Amplitude && shakes.Count > 0 )
			shakes[^1].Amplitude = shake.Amplitude;
		else if ( shake.Command == ShakeCommand.Frequency && shakes.Count > 0 && shake.Frequency > 0 )
			shakes[^1].Frequency = shake.Frequency;
	}

	// shakes for an explosion some distance away that the server does not shake for, by its share of a grenade's
	public void AddBlast( float distance, float size )
	{
		var strength = 1 - distance / (BLAST_REACH * size);

		if ( strength <= 0 || shakes.Any( shake => shake.End - shake.Source.Duration > RealTime.Now - SAME_BLAST ) )
			return;

		var blast = Start( new ViewShake( ShakeCommand.Start, BLAST_AMPLITUDE * strength * MathF.Min( size, 1 ), BLAST_FREQUENCY, BLAST_SECONDS ) );
		blast.IsOwn = true;
		shakes.Add( blast );
	}

	private static Shake Start( ViewShake shake )
	{
		return new Shake { Source = shake, Amplitude = shake.Amplitude, Frequency = shake.Frequency, End = RealTime.Now + shake.Duration };
	}

	// starts covering or clearing the screen
	public void Add( ScreenFade fade )
	{
		if ( (fade.Flags & FadeFlags.Purge) != 0 )
			fades.Clear();

		fades.Add( (fade, RealTime.Now) );
	}

	// shows a text in place of the one on its channel
	public void Add( HudText text )
	{
		texts[text.Channel] = (text, RealTime.Now);
	}

	// moves on with time, called once a frame
	public void Update()
	{
		shakes.RemoveAll( shake => RealTime.Now > shake.End );
		fades.RemoveAll( entry => (entry.Fade.Flags & FadeFlags.StayOut) == 0 && RealTime.Now > entry.Start + entry.Fade.Duration + entry.Fade.Hold );

		foreach ( var (channel, entry) in texts.Where( pair => RealTime.Now > pair.Value.Start + Length( pair.Value.Text ) ).ToList() )
		{
			texts.Remove( channel );
		}

		Offset = Vector3.Zero;
		Roll = 0;

		foreach ( var shake in shakes )
		{
			Advance( shake );
		}
	}

	// returns the colour over the whole screen, which is clear when nothing fades
	public Color GetCover()
	{
		return fades.Select( entry => Unpack( entry.Fade.Colour ).WithAlphaMultiplied( GetStrength( entry.Fade, RealTime.Now - entry.Start ) ) ).OrderByDescending( colour => colour.a ).FirstOrDefault( Color.Transparent );
	}

	// returns how visible a text is, from 0 to 1
	public float GetOpacity( HudText text )
	{
		var age = RealTime.Now - texts[text.Channel].Start;
		var fade_in = text.FadeIn <= 0 ? 1 : age / text.FadeIn;
		var fade_out = text.FadeOut <= 0 ? 1 : (Length( text ) - age) / text.FadeOut;
		return MathF.Min( fade_in, fade_out ).Clamp( 0, 1 );
	}

	// returns a colour the server sent as one number
	public static Color Unpack( uint colour )
	{
		return new Color32( (byte)colour, (byte)(colour >> 8), (byte)(colour >> 16), (byte)(colour >> 24) );
	}

	private static float Length( HudText text )
	{
		return text.FadeIn + text.Hold + text.FadeOut;
	}

	// returns how much of a fade's colour is on screen, which it holds before clearing and after covering
	private static float GetStrength( ScreenFade fade, float age )
	{
		if ( (fade.Flags & FadeFlags.Out) != 0 )
			return fade.Duration <= 0 ? 1 : (age / fade.Duration).Clamp( 0, 1 );

		return fade.Duration <= 0 ? 1 : 1 - ((age - fade.Hold) / fade.Duration).Clamp( 0, 1 );
	}

	// jolts the view in a new direction whenever one is due, less and less until the shake ends
	private void Advance( Shake shake )
	{
		if ( RealTime.Now > shake.NextJolt )
		{
			shake.NextJolt = RealTime.Now + 1 / shake.Frequency;
			shake.Offset = new Vector3( Jolt( shake ), Jolt( shake ), Jolt( shake ) );
			shake.Roll = Jolt( shake ) * ROLL_REACH;
		}

		var left = (shake.End - RealTime.Now) / shake.Source.Duration;
		var speed = left > 0 ? shake.Frequency / left : 0;
		var strength = left * left * MathF.Sin( RealTime.Now * speed );
		Offset += shake.Offset * strength;
		Roll += shake.Roll * strength;
		shake.Amplitude -= shake.Amplitude * (RealTime.Delta / (shake.Source.Duration * shake.Frequency));
	}

	private static float Jolt( Shake shake )
	{
		return Game.Random.Float( -shake.Amplitude, shake.Amplitude );
	}
}
