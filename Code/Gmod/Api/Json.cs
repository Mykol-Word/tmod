using System;
using System.Globalization;
using System.Text;
using Vector = System.Numerics.Vector3;

// turns lua tables into json and back the way gmod does, including what it lets pass
public sealed class Json
{
	private const int MAX_DEPTH = 100;
	private const double MAX_WHOLE = int.MaxValue;

	private readonly LuaApi api;
	private readonly string text;
	private readonly bool keeps_keys;
	private int at;

	private Json( LuaApi api, string text, bool keeps_keys )
	{
		this.api = api;
		this.text = text;
		this.keeps_keys = keeps_keys;
	}

	// returns the table a list or object describes, or null if the text is malformed
	public static LuaTable Read( LuaApi api, string text, bool keeps_keys )
	{
		var reader = new Json( api, text, keeps_keys );

		try
		{
			var value = reader.ReadValue( 0 );
			reader.SkipSpace();
			return reader.at == text.Length ? value.Table : null;
		}
		catch ( FormatException )
		{
			return null;
		}
	}

	// returns a table as json, throwing if it contains itself
	public static string Write( LuaTable table, bool is_pretty )
	{
		var output = new StringBuilder();
		WriteTable( output, table, is_pretty, 0 );
		return output.ToString();
	}

	private static void WriteTable( StringBuilder output, LuaTable table, bool is_pretty, int depth )
	{
		if ( depth > MAX_DEPTH )
			throw new LuaException( "table contains itself" );

		var is_list = IsList( table );
		var is_first = true;
		LuaValue key = default;
		output.Append( is_list ? '[' : '{' );

		while ( table.Next( ref key, out var value ) )
		{
			if ( !CanWrite( key ) || !CanWrite( value ) )
				continue;

			if ( !is_first )
				output.Append( ',' );

			is_first = false;
			StartLine( output, is_pretty, depth + 1 );

			if ( !is_list )
			{
				WriteText( output, key.IsNumber ? LuaNumber.Format( key.Number ) : key.ToString() );
				output.Append( is_pretty ? ": " : ":" );
			}

			WriteValue( output, value, is_pretty, depth + 1 );
		}

		if ( !is_first )
			StartLine( output, is_pretty, depth );

		output.Append( is_list ? ']' : '}' );
	}

	private static void StartLine( StringBuilder output, bool is_pretty, int depth )
	{
		if ( is_pretty )
			output.Append( '\n' ).Append( '\t', depth );
	}

	// returns true if the keys count up from one without gaps
	private static bool IsList( LuaTable table )
	{
		LuaValue key = default;
		var count = 0;

		while ( table.Next( ref key, out _ ) )
		{
			if ( !key.IsNumber )
				return false;

			count++;
		}

		return count == table.Length;
	}

	private static bool CanWrite( in LuaValue value )
	{
		return value.Type is LuaType.Boolean or LuaType.Number or LuaType.String or LuaType.Table || value.Reference is LuaVector;
	}

	private static void WriteValue( StringBuilder output, in LuaValue value, bool is_pretty, int depth )
	{
		if ( value.Table is { } table )
			WriteTable( output, table, is_pretty, depth );
		else if ( value.Reference is LuaVector vector )
			WriteText( output, FormatVector( vector ) );
		else if ( value.IsNumber )
			output.Append( FormatNumber( value.Number ) );
		else if ( value.String is { } known )
			WriteText( output, known.Text );
		else
			output.Append( value.IsTrue ? "true" : "false" );
	}

	private static string FormatVector( LuaVector vector )
	{
		var numbers = string.Join( ' ', new[] { vector.Value.X, vector.Value.Y, vector.Value.Z }.Select( number => ((double)number).ToString( "G6", CultureInfo.InvariantCulture ) ) );
		return vector.IsAngle ? $"{{{numbers}}}" : $"[{numbers}]";
	}

	// returns a number with every digit it needs, and a point if it is whole but large
	private static string FormatNumber( double number )
	{
		if ( !double.IsFinite( number ) )
			return "null";

		if ( number == Math.Truncate( number ) && Math.Abs( number ) <= MAX_WHOLE )
			return ((long)number).ToString( CultureInfo.InvariantCulture );

		if ( Math.Abs( number ) is >= 1e-6 and < 1e21 )
		{
			var text = decimal.Parse( number.ToString( "R", CultureInfo.InvariantCulture ), NumberStyles.Float, CultureInfo.InvariantCulture ).ToString( CultureInfo.InvariantCulture );
			return text.Contains( '.' ) ? text : text + ".0";
		}

		return number.ToString( "R", CultureInfo.InvariantCulture ).Replace( "E-0", "e-" ).Replace( "E+", "e" ).Replace( "E", "e" );
	}

	private static void WriteText( StringBuilder output, string value )
	{
		output.Append( '"' );

		foreach ( var letter in value )
		{
			output.Append( letter switch
			{
				'"' => "\\\"",
				'\\' => "\\\\",
				'\n' => "\\n",
				'\r' => "\\r",
				'\t' => "\\t",
				'\b' => "\\b",
				'\f' => "\\f",
				< ' ' => $"\\u{(int)letter:X4}",
				_ => letter.ToString()
			} );
		}

		output.Append( '"' );
	}

	private LuaValue ReadValue( int depth )
	{
		if ( depth > MAX_DEPTH )
			throw new FormatException();

		SkipSpace();

		switch ( Peek() )
		{
			case '{':
				return ReadObject( depth );
			case '[':
				return ReadList( depth );
			case '"':
				return ReadVector( ReadText() );
		}

		if ( TrySkip( "true" ) )
			return LuaValue.True;

		if ( TrySkip( "false" ) )
			return LuaValue.False;

		return TrySkip( "null" ) ? LuaValue.Nil : ReadNumber();
	}

	private LuaValue ReadList( int depth )
	{
		var table = new LuaTable();
		var index = 0;
		at++;

		while ( !EndsWith( ']', index == 0 ) )
		{
			table.Set( ++index, ReadValue( depth + 1 ) );
		}

		return table;
	}

	private LuaValue ReadObject( int depth )
	{
		var table = new LuaTable();
		var is_first = true;
		at++;

		while ( !EndsWith( '}', is_first ) )
		{
			is_first = false;

			if ( Peek() != '"' )
				throw new FormatException();

			var key = ReadText();
			SkipSpace();
			Expect( ':' );
			table.Set( !keeps_keys && LuaNumber.TryParse( key.Trim(), out var number ) ? number : key, ReadValue( depth + 1 ) );
		}

		return table;
	}

	// moves past a comma, returning true once the list or object is over
	private bool EndsWith( char end, bool is_first )
	{
		SkipSpace();

		if ( !is_first && Peek() != end )
		{
			Expect( ',' );
			SkipSpace();
		}

		if ( Peek() != end )
			return false;

		at++;
		return true;
	}

	private LuaValue ReadNumber()
	{
		var start = at;

		while ( at < text.Length && (char.IsAsciiDigit( text[at] ) || text[at] is '-' or '+' or '.' or 'e' or 'E') )
		{
			at++;
		}

		return double.TryParse( text.AsSpan( start, at - start ), NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) ? number : throw new FormatException();
	}

	private string ReadText()
	{
		var result = new StringBuilder();
		at++;

		while ( Peek() != '"' )
		{
			var letter = text[at++];

			if ( letter < ' ' )
				throw new FormatException();

			if ( letter != '\\' )
			{
				result.Append( letter );
				continue;
			}

			var code = Peek();
			at++;

			if ( code == 'u' )
				ReadUnicode( result );
			else
				result.Append( code switch
				{
					'n' => '\n',
					'r' => '\r',
					't' => '\t',
					'b' => '\b',
					'f' => '\f',
					'"' or '\\' or '/' => code,
					_ => throw new FormatException()
				} );
		}

		at++;
		return result.ToString();
	}

	// adds a letter given by its number as the bytes utf8 has for it
	private void ReadUnicode( StringBuilder result )
	{
		var letters = ReadUnit().ToString();

		if ( char.IsHighSurrogate( letters[0] ) && TrySkip( "\\u" ) )
			letters += ReadUnit();

		foreach ( var value in Encoding.UTF8.GetBytes( letters ) )
		{
			result.Append( (char)value );
		}
	}

	private char ReadUnit()
	{
		if ( at + 4 > text.Length || !ushort.TryParse( text.AsSpan( at, 4 ), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var unit ) )
			throw new FormatException();

		at += 4;
		return (char)unit;
	}

	// returns the vector or angles a string stands for, or the string itself
	private LuaValue ReadVector( string value )
	{
		if ( value.Length < 7 || (value[0], value[^1]) is not (('[', ']') or ('{', '}')) )
			return value;

		var parts = value[1..^1].Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		var numbers = new float[parts.Length];

		for ( var i = 0; i < parts.Length; i++ )
		{
			if ( !float.TryParse( parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i] ) )
				return value;
		}

		if ( numbers.Length != 3 )
			return value;

		var vector = new Vector( numbers[0], numbers[1], numbers[2] );
		return value[0] == '[' ? VectorApi.Make( api, vector ) : AngleApi.Make( api, vector );
	}

	private char Peek()
	{
		return at < text.Length ? text[at] : throw new FormatException();
	}

	private void Expect( char letter )
	{
		if ( Peek() != letter )
			throw new FormatException();

		at++;
	}

	private bool TrySkip( string word )
	{
		if ( string.CompareOrdinal( text, at, word, 0, word.Length ) != 0 )
			return false;

		at += word.Length;
		return true;
	}

	// moves past spaces and comments
	private void SkipSpace()
	{
		while ( at < text.Length )
		{
			if ( text[at] is ' ' or '\t' or '\n' or '\r' )
			{
				at++;
				continue;
			}

			var is_line = string.CompareOrdinal( text, at, "//", 0, 2 ) == 0;

			if ( !is_line && string.CompareOrdinal( text, at, "/*", 0, 2 ) != 0 )
				return;

			var end = text.IndexOf( is_line ? "\n" : "*/", at + 2, StringComparison.Ordinal );
			at = end < 0 ? text.Length : end + (is_line ? 1 : 2);
		}
	}
}
