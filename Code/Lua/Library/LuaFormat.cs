using System;
using System.Globalization;
using System.Text;

// fills in text the way c's printf does, with lua's additions
public static class LuaFormat
{
	private const string FLAGS = "-+ #0";
	private const int MOST_DIGITS = 99;

	private readonly record struct Options( string Flags, int Width, int Precision )
	{
		public bool Has( char flag ) => Flags.Contains( flag );
	}

	// returns the first argument filled in with the others
	public static string Format( LuaCall call )
	{
		var format = call.String( 1 );
		var result = new StringBuilder();
		var argument = 1;

		for ( var i = 0; i < format.Length; i++ )
		{
			if ( format[i] != '%' )
			{
				result.Append( format[i] );
				continue;
			}

			if ( ++i < format.Length && format[i] == '%' )
			{
				result.Append( '%' );
				continue;
			}

			var options = ReadOptions( format, ref i );

			if ( i >= format.Length )
				throw new LuaException( "invalid option '%' to 'format'" );

			if ( ++argument > call.Count )
				throw call.Fail( argument, "no value" );

			result.Append( FormatValue( call, argument, format[i], options ) );
		}

		return result.ToString();
	}

	private static Options ReadOptions( string format, ref int at )
	{
		var start = at;

		while ( at < format.Length && FLAGS.Contains( format[at] ) )
		{
			at++;
		}

		var flags = format[start..at];
		var width = ReadDigits( format, ref at );
		var precision = -1;

		if ( at < format.Length && format[at] == '.' )
		{
			at++;
			precision = ReadDigits( format, ref at );
		}

		return new Options( flags, width, precision );
	}

	private static int ReadDigits( string format, ref int at )
	{
		var value = 0;

		while ( at < format.Length && char.IsAsciiDigit( format[at] ) )
		{
			value = value * 10 + (format[at++] - '0');

			if ( value > MOST_DIGITS )
				throw new LuaException( "invalid format (width or precision too long)" );
		}

		return value;
	}

	private static string FormatValue( LuaCall call, int index, char kind, Options options )
	{
		switch ( kind )
		{
			case 'c':
				return Pad( ((char)(byte)call.Integer( index )).ToString(), options with { Flags = options.Flags.Replace( "0", "" ) } );
			case 'd' or 'i':
				return FormatWhole( call.Number( index ), options );
			case 'u':
				return Pad( AddZeros( ToUnsigned( call.Number( index ) ).ToString( CultureInfo.InvariantCulture ), options ), options );
			case 'x' or 'X':
				return FormatHex( ToUnsigned( call.Number( index ) ), kind, options );
			case 'o':
				return Pad( AddZeros( ToOctal( ToUnsigned( call.Number( index ) ) ), options ), options );
			case 'e' or 'E' or 'f' or 'F' or 'g' or 'G' or 'a' or 'A':
				return FormatFraction( call.Number( index ), kind, options );
			case 'p':
				return Pad( $"0x{call.Any( index ).Reference?.GetHashCode() ?? 0:x8}", options );
			case 'q':
				return Quote( call.String( index ) );
			case 's':
				var text = call.Runtime.ToText( call.Any( index ) );
				return Pad( options.Precision >= 0 && options.Precision < text.Length ? text[..options.Precision] : text, options with { Flags = options.Flags.Replace( "0", "" ) } );
			default:
				throw new LuaException( $"invalid option '%{kind}' to 'format'" );
		}
	}

	private static string FormatWhole( double number, Options options )
	{
		var whole = (long)number;
		var digits = whole == long.MinValue ? "9223372036854775808" : Math.Abs( whole ).ToString( CultureInfo.InvariantCulture );
		return Pad( GetSign( whole < 0, options ) + AddZeros( digits, options ), options );
	}

	private static string FormatHex( ulong number, char kind, Options options )
	{
		var digits = AddZeros( number.ToString( kind == 'x' ? "x" : "X", CultureInfo.InvariantCulture ), options );
		return Pad( options.Has( '#' ) && number != 0 ? $"0{kind}{digits}" : digits, options );
	}

	private static string FormatFraction( double number, char kind, Options options )
	{
		var size = Math.Abs( number );
		var precision = options.Precision < 0 ? 6 : options.Precision;

		var text = char.ToLowerInvariant( kind ) switch
		{
			'e' => LuaNumber.FormatScientific( size, precision ),
			'f' => LuaNumber.FormatFixed( size, precision ),
			'g' => LuaNumber.FormatGeneral( size, precision, options.Has( '#' ) ),
			_ => FormatBits( size, options.Precision )
		};

		// zeros in front of these would read as digits
		if ( !double.IsFinite( number ) )
			options = options with { Flags = options.Flags.Replace( "0", "" ) };

		text = GetSign( double.IsNegative( number ) && !double.IsNaN( number ), options ) + text;
		return Pad( char.IsAsciiLetterUpper( kind ) ? text.ToUpperInvariant() : text, options );
	}

	// returns a number's exact value in hex with a power of two
	private static string FormatBits( double number, int precision )
	{
		if ( number == 0 || !double.IsFinite( number ) )
			return number == 0 ? "0x0p+0" : LuaNumber.Format( number );

		var bits = BitConverter.DoubleToInt64Bits( number );
		var exponent = (int)(bits >> 52 & 0x7ff) - 1023;
		var digits = (bits & 0xfffffffffffff).ToString( "x13", CultureInfo.InvariantCulture );
		digits = precision >= 0 && precision < digits.Length ? digits[..precision] : digits.TrimEnd( '0' );
		return $"0x1{(digits == "" ? "" : ".")}{digits}p{(exponent < 0 ? "-" : "+")}{Math.Abs( exponent )}";
	}

	private static string GetSign( bool is_negative, Options options )
	{
		if ( is_negative )
			return "-";

		return options.Has( '+' ) ? "+" : options.Has( ' ' ) ? " " : "";
	}

	private static ulong ToUnsigned( double number )
	{
		return number >= long.MaxValue ? (ulong)number : (ulong)(long)number;
	}

	private static string ToOctal( ulong number )
	{
		var digits = new StringBuilder();

		do
		{
			digits.Insert( 0, (char)('0' + (int)(number & 7)) );
			number >>= 3;
		}
		while ( number > 0 );

		return digits.ToString();
	}

	// a whole number's precision is its least number of digits
	private static string AddZeros( string digits, Options options )
	{
		return digits.PadLeft( Math.Max( 0, options.Precision ), '0' );
	}

	// widens text to what was asked, with zeros after any sign if those were
	private static string Pad( string text, Options options )
	{
		if ( text.Length >= options.Width )
			return text;

		if ( options.Has( '-' ) )
			return text.PadRight( options.Width );

		if ( !options.Has( '0' ) )
			return text.PadLeft( options.Width );

		var start = text[0] is '-' or '+' or ' ' ? 1 : 0;

		if ( text.AsSpan( start ).StartsWith( "0x", StringComparison.OrdinalIgnoreCase ) )
			start += 2;

		return text[..start] + text[start..].PadLeft( options.Width - start, '0' );
	}

	// returns text as lua source that means the same
	private static string Quote( string text )
	{
		var result = new StringBuilder( "\"" );

		for ( var i = 0; i < text.Length; i++ )
		{
			var letter = text[i];

			if ( letter is '"' or '\\' or '\n' )
				result.Append( '\\' ).Append( letter );
			else if ( letter < 32 || letter == 127 )
				result.Append( '\\' ).Append( i + 1 < text.Length && char.IsAsciiDigit( text[i + 1] ) ? $"{(int)letter:000}" : $"{(int)letter}" );
			else
				result.Append( letter );
		}

		return result.Append( '"' ).ToString();
	}
}
