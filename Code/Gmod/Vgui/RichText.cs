using System;

// text in several colours that lines are added to, like a chat box
public sealed class RichText
{
	private const int MAX_PIECES = 4096;

	private readonly List<(string Text, Paint Colour)> pieces = new();
	private readonly List<List<(string Text, Paint Colour)>> lines = new();
	private (float Width, string Font) wrapped_for;

	public Paint Colour { get; set; } = new( byte.MaxValue, byte.MaxValue, byte.MaxValue );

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

		pieces.Add( (text, Colour) );
		wrapped_for = default;
	}

	public void ScrollTo( int line )
	{
		Scroll = Math.Clamp( line, 0, Math.Max( lines.Count - 1, 0 ) );
	}

	// returns the lines for a width, broken between words
	public List<List<(string Text, Paint Colour)>> Wrap( float width, string font, SurfaceApi surface )
	{
		if ( wrapped_for == (width, font) )
			return lines;

		wrapped_for = (width, font);
		lines.Clear();
		lines.Add( new() );
		var used = 0f;

		foreach ( var (text, colour) in pieces )
		{
			foreach ( var word in SplitWords( text ) )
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

				lines[^1].Add( (word, colour) );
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
