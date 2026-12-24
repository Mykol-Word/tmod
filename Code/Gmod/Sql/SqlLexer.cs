// splits queries into words, signs and quoted text
public static class SqlLexer
{
	private static readonly string[] LONG_SIGNS = ["==", "!=", "<>", "<=", ">=", "||"];

	// returns every word, where quoted ones keep their quotes
	public static List<string> Read( string text )
	{
		var words = new List<string>();
		var at = 0;

		while ( at < text.Length )
		{
			if ( char.IsWhiteSpace( text[at] ) )
			{
				at++;
				continue;
			}

			if ( string.CompareOrdinal( text, at, "--", 0, 2 ) == 0 )
			{
				var line = text.IndexOf( '\n', at );
				at = line < 0 ? text.Length : line;
				continue;
			}

			var end = FindEnd( text, at );
			words.Add( text[at..end] );
			at = end;
		}

		return words;
	}

	// returns the text a quoted word stands for, or the word itself
	public static string Unquote( string word )
	{
		if ( word.Length < 2 || word[0] is not ('\'' or '"' or '`' or '[') )
			return word;

		return word[1..^1].Replace( $"{word[0]}{word[0]}", word[0].ToString() );
	}

	private static int FindEnd( string text, int start )
	{
		var first = text[start];

		if ( first is '\'' or '"' or '`' or '[' )
			return FindQuote( text, start, first == '[' ? ']' : first );

		var end = start;

		while ( end < text.Length && (char.IsLetterOrDigit( text[end] ) || text[end] == '_' || text[end] == '.' && char.IsAsciiDigit( first ) || text[end] > '\x7f') )
		{
			end++;
		}

		if ( end > start )
			return end;

		return LONG_SIGNS.Any( sign => string.CompareOrdinal( text, start, sign, 0, sign.Length ) == 0 ) ? start + 2 : start + 1;
	}

	// returns the place after a closing quote, where two in a row are one letter of the text
	private static int FindQuote( string text, int start, char quote )
	{
		for ( var i = start + 1; i < text.Length; i++ )
		{
			if ( text[i] != quote )
				continue;

			if ( i + 1 < text.Length && text[i + 1] == quote && quote != ']' )
				i++;
			else
				return i + 1;
		}

		throw new SqlException( $"unrecognized token: \"{text[start..]}\"" );
	}
}
