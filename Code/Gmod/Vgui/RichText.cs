using System;

// a piece of text in one look, with the name scripts gave it if it can be pressed
public readonly record struct RichPiece( string Text, Paint Colour, string Link )
{
	// when it is gone, and how long it takes to go, if it ever does
	public double End { get; init; }
	public double FadeTime { get; init; }

	// returns the colour at a time, in seconds
	public Paint GetColour( double now )
	{
		return FadeTime <= 0 ? Colour : Colour with { Alpha = (byte)(Colour.Alpha * Math.Clamp( (End - now) / FadeTime, 0, 1 )) };
	}
}

// text in several colours that lines are added to, like a chat box
public sealed class RichText
{
	private const int MAX_PIECES = 4096;

	private readonly List<RichPiece> pieces = new();
	private readonly List<List<RichPiece>> lines = new();
	private (float Width, string Font) wrapped_for;

	public Paint Colour { get; set; } = new( byte.MaxValue, byte.MaxValue, byte.MaxValue );

	// the name of what can be pressed among what is added now, or null
	public string Link { get; set; }

	// how high a line is, or below zero for as high as its font
	public float LineHeight { get; set; } = -1;

	// how many lines are below what is shown
	public int Scroll { get; private set; }
	public string Text => string.Concat( pieces.Select( piece => piece.Text ) );

	public void Clear()
	{
		pieces.Clear();
		wrapped_for = default;
		Scroll = 0;
	}

	public void Append( string text )
	{
		if ( pieces.Count >= MAX_PIECES )
			pieces.RemoveAt( 0 );

		pieces.Add( new RichPiece( text, Colour, Link ) );
		wrapped_for = default;
	}

	// has what was added last go away at a time
	public void Fade( double end, double length )
	{
		if ( pieces.Count == 0 )
			return;

		pieces[^1] = pieces[^1] with { End = end, FadeTime = length };
		wrapped_for = default;
	}

	// shows what fades again, all of it or only what is gone, for some seconds or for good
	public void ResetFades( double now, bool is_kept, bool only_gone, double sustain )
	{
		for ( var i = 0; i < pieces.Count; i++ )
		{
			var piece = pieces[i];

			if ( piece.FadeTime > 0 && (!only_gone || piece.End <= now) )
				pieces[i] = piece with { End = is_kept ? double.PositiveInfinity : now + Math.Max( sustain, piece.FadeTime ) };
		}

		wrapped_for = default;
	}

	public void ScrollTo( int line )
	{
		Scroll = Math.Max( line, 0 );
	}

	public void ScrollToStart()
	{
		Scroll = int.MaxValue;
	}

	// returns the lines to show where only some of them fit
	public List<List<RichPiece>> GetShown( int count )
	{
		Scroll = Math.Clamp( Scroll, 0, Math.Max( lines.Count - count, 0 ) );
		return lines.SkipLast( Scroll ).TakeLast( count ).ToList();
	}

	// returns the lines for a width, broken between words
	public List<List<RichPiece>> Wrap( float width, string font, SurfaceApi surface )
	{
		if ( wrapped_for == (width, font) )
			return lines;

		wrapped_for = (width, font);
		lines.Clear();
		lines.Add( new() );
		var used = 0f;

		foreach ( var piece in pieces )
		{
			foreach ( var word in SplitWords( piece.Text ) )
			{
				if ( word == "\n" )
				{
					lines.Add( new() );
					used = 0;
					continue;
				}

				var size = surface.Measure( word, font ).Width;

				if ( used > 0 && used + size > width )
				{
					lines.Add( new() );
					used = 0;
				}

				lines[^1].Add( piece with { Text = word } );
				used += size;
			}
		}

		return lines;
	}

	// returns the words of a text with the space after them, and line breaks on their own
	public static IEnumerable<string> SplitWords( string text )
	{
		var start = 0;

		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] is not (' ' or '\n') )
				continue;

			var end = text[i] == ' ' ? i + 1 : i;

			if ( end > start )
				yield return text[start..end];

			if ( text[i] == '\n' )
				yield return "\n";

			start = i + 1;
		}

		if ( start < text.Length )
			yield return text[start..];
	}
}
