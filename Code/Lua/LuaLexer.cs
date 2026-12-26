using System;
using System.Globalization;
using System.Text;

// splits gmod lua into tokens; every char is one byte of the original file
public sealed class LuaLexer
{
	private const char END = '\0';

	// goto is missing because luajit still allows it as a name, so the parser has to decide
	private static readonly HashSet<string> KEYWORDS = new()
	{
		"and", "break", "continue", "do", "else", "elseif", "end", "false", "for", "function", "if", "in",
		"local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while"
	};

	// longest first so that a prefix never wins
	private static readonly string[] SYMBOLS =
	{
		"...", "..", "==", "~=", "!=", "<=", ">=", "&&", "||", "::",
		"+", "-", "*", "/", "%", "^", "#", "<", ">", "=", "(", ")", "{", "}", "[", "]", ";", ":", ",", ".", "!"
	};

	// what gmod replaces with source of its own before compiling
	private const string BASE_CLASS = "DEFINE_BASECLASS";
	private static readonly byte[] BASE_CLASS_SOURCE = Encoding.ASCII.GetBytes( "local BaseClass = baseclass.Get" );

	private static readonly Dictionary<string, string> ALIASES = new()
	{
		["&&"] = "and",
		["||"] = "or",
		["!"] = "not",
		["!="] = "~="
	};

	private readonly string source;
	private int position;
	private int line = 1;

	private char Current => Peek( 0 );

	private LuaLexer( string source )
	{
		this.source = source;
	}

	// returns every token in a file, throwing if the source is malformed
	public static List<LuaToken> Tokenize( byte[] file )
	{
		var lexer = new LuaLexer( Encoding.Latin1.GetString( file ) );
		var tokens = new List<LuaToken>();
		lexer.SkipHeader();

		do
		{
			var token = lexer.Next();

			if ( token is { Type: LuaTokenType.Name, Text: BASE_CLASS } )
				tokens.AddRange( Tokenize( BASE_CLASS_SOURCE ).SkipLast( 1 ).Select( part => part with { Line = token.Line } ) );
			else
				tokens.Add( token );
		}
		while ( tokens.Count == 0 || tokens[^1].Type != LuaTokenType.End );

		return tokens;
	}

	// skips a byte order mark and an opening # line
	private void SkipHeader()
	{
		if ( Matches( "\u00ef\u00bb\u00bf" ) )
			position += 3;

		if ( Current == '#' )
			SkipLine();
	}

	// returns the token after any whitespace and comments
	private LuaToken Next()
	{
		SkipBlank();
		var start = line;

		if ( position >= source.Length )
			return new LuaToken( LuaTokenType.End, "", start );

		if ( IsNameStart( Current ) )
			return ReadName();

		if ( char.IsAsciiDigit( Current ) || (Current == '.' && char.IsAsciiDigit( Peek( 1 ) )) )
			return new LuaToken( LuaTokenType.Number, ReadNumber(), start );

		if ( Current == '"' || Current == '\'' )
			return new LuaToken( LuaTokenType.String, ReadString(), start );

		if ( Current == '[' && LongBracketLevel() is { } level )
			return new LuaToken( LuaTokenType.String, ReadLong( level, "string" ), start );

		return ReadSymbol();
	}

	// moves past whitespace and lua or c style comments
	private void SkipBlank()
	{
		while ( position < source.Length )
		{
			if ( char.IsWhiteSpace( Current ) )
				Advance();
			else if ( Matches( "--" ) )
				SkipLuaComment();
			else if ( Matches( "//" ) )
				SkipLine();
			else if ( Matches( "/*" ) )
				SkipBlockComment();
			else
				return;
		}
	}

	// moves past a -- comment, which may be a long bracket
	private void SkipLuaComment()
	{
		position += 2;

		if ( Current == '[' && LongBracketLevel() is { } level )
			ReadLong( level, "comment" );
		else
			SkipLine();
	}

	// moves past a c style block comment
	private void SkipBlockComment()
	{
		position += 2;

		while ( !Matches( "*/" ) )
		{
			// gmod lets a file end in one of these
			if ( position >= source.Length )
				return;

			Advance();
		}

		position += 2;
	}

	// moves to the end of the current line
	private void SkipLine()
	{
		while ( position < source.Length && Current is not ('\n' or '\r') )
		{
			position++;
		}
	}

	// returns a name or keyword token
	private LuaToken ReadName()
	{
		var start = position;

		while ( IsNameStart( Current ) || char.IsAsciiDigit( Current ) )
		{
			position++;
		}

		var text = source[start..position];
		return new LuaToken( KEYWORDS.Contains( text ) ? LuaTokenType.Keyword : LuaTokenType.Name, text, line );
	}

	// returns the text of a number, leaving its value to the parser
	private string ReadNumber()
	{
		var start = position;
		var is_hex = Current == '0' && char.ToLowerInvariant( Peek( 1 ) ) == 'x';
		var exponent = is_hex ? 'p' : 'e';

		while ( char.IsAsciiLetterOrDigit( Current ) || Current == '.' )
		{
			var was_exponent = char.ToLowerInvariant( Current ) == exponent;
			position++;

			if ( was_exponent && (Current == '+' || Current == '-') )
				position++;
		}

		return source[start..position];
	}

	// returns a symbol token with gmod's aliases replaced
	private LuaToken ReadSymbol()
	{
		foreach ( var symbol in SYMBOLS )
		{
			if ( !Matches( symbol ) )
				continue;

			position += symbol.Length;

			var text = ALIASES.GetValueOrDefault( symbol, symbol );
			return new LuaToken( KEYWORDS.Contains( text ) ? LuaTokenType.Keyword : LuaTokenType.Symbol, text, line );
		}

		throw new LuaSyntaxException( $"unexpected symbol near '{Current}'", line );
	}

	// returns the value of a quoted string
	private string ReadString()
	{
		var quote = Current;
		var start = position;
		var value = new StringBuilder();
		position++;

		while ( Current != quote )
		{
			if ( position >= source.Length || Current == '\n' )
				throw new LuaSyntaxException( $"unfinished string near '{(position >= source.Length ? "<eof>" : source[start..position])}'", line );

			if ( Current == '\\' )
				ReadEscape( value );
			else
				value.Append( Advance() );
		}

		position++;
		return value.ToString();
	}

	// appends the character an escape sequence stands for
	private void ReadEscape( StringBuilder value )
	{
		position++;

		if ( char.IsAsciiDigit( Current ) )
		{
			value.Append( ReadDecimalEscape() );
			return;
		}

		var escape = Advance();

		switch ( escape )
		{
			case 'a':
				value.Append( '\a' );
				break;
			case 'b':
				value.Append( '\b' );
				break;
			case 'f':
				value.Append( '\f' );
				break;
			case 'n':
				value.Append( '\n' );
				break;
			case 'r':
				value.Append( '\r' );
				break;
			case 't':
				value.Append( '\t' );
				break;
			case 'v':
				value.Append( '\v' );
				break;
			case 'x':
				value.Append( ReadHexEscape() );
				break;
			case 'u':
				value.Append( ReadUnicodeEscape() );
				break;
			case 'z':
				while ( position < source.Length && char.IsWhiteSpace( Current ) )
				{
					Advance();
				}
				break;
			case '\r':
				if ( Current == '\n' )
					Advance();
				value.Append( '\n' );
				break;
			default:
				value.Append( escape );
				break;
		}
	}

	// returns the byte written as up to three decimal digits
	private char ReadDecimalEscape()
	{
		var code = 0;

		for ( var i = 0; i < 3 && char.IsAsciiDigit( Current ); i++ )
		{
			code = code * 10 + (Advance() - '0');
		}

		if ( code > byte.MaxValue )
			throw new LuaSyntaxException( "invalid escape sequence near '''", line );

		return (char)code;
	}

	// returns the byte written as two hex digits
	private char ReadHexEscape()
	{
		if ( position + 2 > source.Length || !byte.TryParse( source.Substring( position, 2 ), NumberStyles.AllowHexSpecifier, null, out var code ) )
			throw new LuaSyntaxException( "invalid escape sequence near '''", line );

		position += 2;
		return (char)code;
	}

	// returns the utf8 bytes of a character written as its number in curly brackets
	private string ReadUnicodeEscape()
	{
		var end = source.IndexOf( '}', position );

		if ( Current != '{' || end < 0 || !int.TryParse( source.AsSpan( position + 1, end - position - 1 ), NumberStyles.AllowHexSpecifier, null, out var code ) || !Rune.IsValid( code ) )
			throw new LuaSyntaxException( "invalid escape sequence near '''", line );

		position = end + 1;
		return Encoding.Latin1.GetString( Encoding.UTF8.GetBytes( new Rune( code ).ToString() ) );
	}

	// returns the number of equals signs in a long bracket, or null if this is not one
	private int? LongBracketLevel()
	{
		var level = 0;

		while ( Peek( level + 1 ) == '=' )
		{
			level++;
		}

		return Peek( level + 1 ) == '[' ? level : null;
	}

	// returns the text inside a long bracket of the given level
	private string ReadLong( int level, string kind )
	{
		var start = line;
		var close = "]" + new string( '=', level ) + "]";
		var value = new StringBuilder();
		position += level + 2;

		if ( Current == '\r' )
			position++;

		if ( Current == '\n' )
			Advance();

		while ( !Matches( close ) )
		{
			if ( position >= source.Length )
				throw new LuaSyntaxException( $"unfinished long {kind} near '<eof>'", start );

			value.Append( Advance() );
		}

		position += close.Length;
		return value.Replace( "\r\n", "\n" ).ToString();
	}

	// returns the current character and moves past it, counting lines
	private char Advance()
	{
		var current = Current;
		position++;

		if ( current == '\n' || current == '\r' && Peek( 0 ) != '\n' )
			line++;

		return current;
	}

	// returns a character ahead, or the end marker past the last one
	private char Peek( int ahead )
	{
		return position + ahead < source.Length ? source[position + ahead] : END;
	}

	// returns true if the text comes next
	private bool Matches( string text )
	{
		return string.CompareOrdinal( source, position, text, 0, text.Length ) == 0;
	}

	// returns true for characters that can begin a name, which in luajit includes every high byte
	private static bool IsNameStart( char value )
	{
		return char.IsAsciiLetter( value ) || value == '_' || value > 127;
	}
}
