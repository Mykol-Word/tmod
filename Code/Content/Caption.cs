using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

// one caption without the marks that say how to show it: its colour if it has one, if it is for something else than speech, and how long before it may come again
public readonly record struct Caption( string Text, (byte Red, byte Green, byte Blue)? Colour, bool IsEffect, float Rest )
{
	private static readonly Regex MARK = new( "<([^<>:]+)(?::([^<>]*))?>" );

	// reads a caption the way source writes them
	public static Caption Read( string written )
	{
		var text = new StringBuilder();
		(byte, byte, byte)? colour = null;
		var is_effect = false;
		var rest = 0f;
		var last = 0;

		foreach ( Match mark in MARK.Matches( written ) )
		{
			text.Append( written, last, mark.Index - last );
			last = mark.Index + mark.Length;
			var value = mark.Groups[2].Value;

			switch ( mark.Groups[1].Value.ToLowerInvariant() )
			{
				case "clr":
					colour ??= ReadColour( value );
					break;
				case "playerclr":
					colour ??= ReadColour( value.Split( ':' )[0] );
					break;
				case "sfx":
					is_effect = true;
					break;
				case "norepeat":
					float.TryParse( value, CultureInfo.InvariantCulture, out rest );
					break;
				case "cr":
					text.Append( '\n' );
					break;
			}
		}

		text.Append( written, last, written.Length - last );
		return new Caption( text.ToString().Trim(), colour, is_effect, rest );
	}

	private static (byte, byte, byte)? ReadColour( string value )
	{
		var parts = value.Split( ',' );
		return parts.Length >= 3 && byte.TryParse( parts[0], out var red ) && byte.TryParse( parts[1], out var green ) && byte.TryParse( parts[2], out var blue ) ? (red, green, blue) : null;
	}
}
