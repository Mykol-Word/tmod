using System;

// matches lua's patterns against text
public sealed class LuaPattern
{
	private const int MAX_CAPTURES = 32;
	private const int MAX_DEPTH = 200;
	private const int FAILED = -1;

	// lengths of captures that are still open, or that stand for a place in the text
	private const int UNFINISHED = -1;
	private const int PLACE = -2;

	private readonly LuaRuntime runtime;
	private readonly string text;
	private readonly string pattern;
	private readonly (int Start, int Length)[] captures = new (int, int)[MAX_CAPTURES];
	private int capture_count;
	private int depth;

	public LuaPattern( LuaRuntime runtime, string text, string pattern )
	{
		this.runtime = runtime;
		this.text = text;
		this.pattern = pattern;
	}

	// returns where a match that begins at a place ends, or -1 if there is none
	public int Match( int start, int pattern_start )
	{
		capture_count = 0;
		depth = 0;
		return Step( start, pattern_start );
	}

	// returns the captures of the last match, or all of it if the pattern has none
	public LuaValue[] GetCaptures( int start, int end, bool is_whole_included = true )
	{
		if ( capture_count == 0 && is_whole_included )
			return new LuaValue[] { text[start..end] };

		var values = new LuaValue[capture_count];

		for ( var i = 0; i < values.Length; i++ )
		{
			values[i] = GetCapture( i, start, end );
		}

		return values;
	}

	public string GetWhole( int start, int end )
	{
		return text[start..end];
	}

	// returns one capture of the last match, where the first is all of it if the pattern has none
	public LuaValue GetCapture( int index, int start, int end )
	{
		if ( index >= capture_count )
			return index == 0 ? text[start..end] : throw new LuaException( "invalid capture index" );

		var (first, length) = captures[index];

		if ( length == UNFINISHED )
			throw new LuaException( "unfinished capture" );

		return length == PLACE ? first + 1 : text.Substring( first, length );
	}

	private int Step( int at, int part )
	{
		if ( ++depth > MAX_DEPTH )
			throw new LuaException( "pattern too complex" );

		try
		{
			while ( part < pattern.Length )
			{
				runtime.Spend();

				switch ( pattern[part] )
				{
					case '(':
						return Open( at, part );
					case ')':
						return Close( at, part );
					case '$' when part + 1 == pattern.Length:
						return at == text.Length ? at : FAILED;
					case '%' when part + 1 < pattern.Length && pattern[part + 1] == 'b':
						at = MatchBalance( at, part + 2 );
						part += 4;

						if ( at == FAILED )
							return FAILED;
						continue;
					case '%' when part + 1 < pattern.Length && pattern[part + 1] == 'f':
						part += 2;

						if ( part >= pattern.Length || pattern[part] != '[' )
							throw new LuaException( "missing '[' after '%f' in pattern" );

						var set_end = FindEnd( part );
						var previous = at == 0 ? '\0' : text[at - 1];
						var current = at < text.Length ? text[at] : '\0';

						if ( IsInSet( previous, part, set_end - 1 ) || !IsInSet( current, part, set_end - 1 ) )
							return FAILED;

						part = set_end;
						continue;
					case '%' when part + 1 < pattern.Length && char.IsAsciiDigit( pattern[part + 1] ):
						at = MatchCapture( at, pattern[part + 1] );
						part += 2;

						if ( at == FAILED )
							return FAILED;
						continue;
				}

				var end = FindEnd( part );
				var repeat = end < pattern.Length ? pattern[end] : '\0';

				switch ( repeat )
				{
					case '?':
						if ( IsMatch( at, part, end ) && Step( at + 1, end + 1 ) is var rest and not FAILED )
							return rest;

						part = end + 1;
						continue;
					case '+':
						return IsMatch( at, part, end ) ? MatchMost( at + 1, part, end ) : FAILED;
					case '*':
						return MatchMost( at, part, end );
					case '-':
						return MatchLeast( at, part, end );
				}

				if ( !IsMatch( at, part, end ) )
					return FAILED;

				at++;
				part = end;
			}

			return at;
		}
		finally
		{
			depth--;
		}
	}

	private int Open( int at, int part )
	{
		if ( capture_count >= MAX_CAPTURES )
			throw new LuaException( "too many captures" );

		var is_place = part + 1 < pattern.Length && pattern[part + 1] == ')';
		captures[capture_count++] = (at, is_place ? PLACE : UNFINISHED);
		var end = Step( at, part + (is_place ? 2 : 1) );

		if ( end == FAILED )
			capture_count--;

		return end;
	}

	private int Close( int at, int part )
	{
		var index = capture_count - 1;

		while ( index >= 0 && captures[index].Length != UNFINISHED )
		{
			index--;
		}

		if ( index < 0 )
			throw new LuaException( "invalid pattern capture" );

		captures[index].Length = at - captures[index].Start;
		var end = Step( at, part + 1 );

		if ( end == FAILED )
			captures[index].Length = UNFINISHED;

		return end;
	}

	// matches from an opening character to the one that closes it
	private int MatchBalance( int at, int part )
	{
		if ( part + 1 >= pattern.Length )
			throw new LuaException( "unbalanced pattern" );

		if ( at >= text.Length || text[at] != pattern[part] )
			return FAILED;

		var level = 1;

		for ( var i = at + 1; i < text.Length; i++ )
		{
			if ( text[i] == pattern[part + 1] )
			{
				if ( --level == 0 )
					return i + 1;
			}
			else if ( text[i] == pattern[part] )
			{
				level++;
			}
		}

		return FAILED;
	}

	// matches what an earlier capture did
	private int MatchCapture( int at, char digit )
	{
		var index = digit - '1';

		if ( index < 0 || index >= capture_count || captures[index].Length == UNFINISHED )
			throw new LuaException( "invalid capture index" );

		var (start, length) = captures[index];
		return length >= 0 && string.CompareOrdinal( text, start, text, at, length ) == 0 && at + length <= text.Length ? at + length : FAILED;
	}

	private int MatchMost( int at, int part, int end )
	{
		var count = 0;

		while ( IsMatch( at + count, part, end ) )
		{
			count++;
		}

		runtime.Spend( count );

		for ( ; count >= 0; count-- )
		{
			if ( Step( at + count, end + 1 ) is var rest and not FAILED )
				return rest;
		}

		return FAILED;
	}

	private int MatchLeast( int at, int part, int end )
	{
		while ( true )
		{
			if ( Step( at, end + 1 ) is var rest and not FAILED )
				return rest;

			if ( !IsMatch( at, part, end ) )
				return FAILED;

			at++;
		}
	}

	// returns the end of the character, class or set at a place in the pattern
	private int FindEnd( int part )
	{
		var start = pattern[part++];

		if ( start == '%' )
			return part < pattern.Length ? part + 1 : throw new LuaException( "malformed pattern (ends with '%')" );

		if ( start != '[' )
			return part;

		if ( part < pattern.Length && pattern[part] == '^' )
			part++;

		// a bracket right after the first is part of the set
		do
		{
			if ( part >= pattern.Length )
				throw new LuaException( "malformed pattern (missing ']')" );

			if ( pattern[part++] == '%' )
				part++;
		}
		while ( part >= pattern.Length || pattern[part] != ']' );

		return part + 1;
	}

	private bool IsMatch( int at, int part, int end )
	{
		if ( at >= text.Length )
			return false;

		return pattern[part] switch
		{
			'.' => true,
			'%' => IsInClass( text[at], pattern[part + 1] ),
			'[' => IsInSet( text[at], part, end - 1 ),
			_ => pattern[part] == text[at]
		};
	}

	// returns true if a character is in the set between two places of the pattern
	private bool IsInSet( char letter, int part, int end )
	{
		var is_wanted = true;
		part++;

		if ( pattern[part] == '^' )
		{
			is_wanted = false;
			part++;
		}

		while ( part < end )
		{
			if ( pattern[part] == '%' )
			{
				if ( IsInClass( letter, pattern[part + 1] ) )
					return is_wanted;

				part += 2;
			}
			else if ( part + 2 < end && pattern[part + 1] == '-' )
			{
				if ( letter >= pattern[part] && letter <= pattern[part + 2] )
					return is_wanted;

				part += 3;
			}
			else if ( pattern[part++] == letter )
			{
				return is_wanted;
			}
		}

		return !is_wanted;
	}

	// returns true if a character is of the kind a letter stands for, where capitals stand for all others
	private static bool IsInClass( char letter, char kind )
	{
		bool? is_in = char.ToLowerInvariant( kind ) switch
		{
			'a' => char.IsAsciiLetter( letter ),
			'c' => letter < 32 || letter == 127,
			'd' => char.IsAsciiDigit( letter ),
			'l' => char.IsAsciiLetterLower( letter ),
			'p' => letter > 32 && letter < 127 && !char.IsAsciiLetterOrDigit( letter ),
			's' => letter == ' ' || (letter >= '\t' && letter <= '\r'),
			'u' => char.IsAsciiLetterUpper( letter ),
			'w' => char.IsAsciiLetterOrDigit( letter ),
			'x' => char.IsAsciiHexDigit( letter ),
			'g' => letter > 32 && letter < 127,
			'z' => letter == '\0',
			_ => null
		};

		return is_in is { } known ? known != char.IsAsciiLetterUpper( kind ) : kind == letter;
	}
}
