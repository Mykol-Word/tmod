using System;
using System.Globalization;
using System.Text;

// turns numbers into text and back the way luajit does
public static class LuaNumber
{
	private const int DIGITS = 14;
	private const int EXTRA_DIGITS = 24;

	// how large and precise numbers can be while a double still tells which way their last digit rounds
	private const int MOST_QUICK_DECIMALS = 6;
	private const double MOST_QUICK = 1e9;
	private const double CLOSE = 1e-5;
	private const double LARGEST_PLAIN = 1e14;

	// returns a number the way tostring shows it
	public static string Format( double value )
	{
		if ( value == Math.Floor( value ) && Math.Abs( value ) < LARGEST_PLAIN )
			return value == 0 && double.IsNegative( value ) ? "-0" : ((long)value).ToString( CultureInfo.InvariantCulture );

		return FormatGeneral( value, DIGITS, false );
	}

	// returns a number the way c's %g does
	public static string FormatGeneral( double value, int count, bool keep_zeros )
	{
		if ( FormatSpecial( value ) is { } special )
			return special;

		count = Math.Max( 1, count );
		var (digits, exponent) = value == 0 ? (new string( '0', count ), 0) : Round( Math.Abs( value ), count );
		var is_plain = exponent >= -4 && exponent < count;
		var text = is_plain ? PlacePoint( digits, exponent ) : PlacePoint( digits, 0 );

		if ( !keep_zeros && text.Contains( '.' ) )
			text = text.TrimEnd( '0' ).TrimEnd( '.' );

		return (double.IsNegative( value ) ? "-" : "") + text + (is_plain ? "" : FormatExponent( exponent ));
	}

	// returns a number the way c's %f does
	public static string FormatFixed( double value, int decimals )
	{
		if ( FormatSpecial( value ) is { } special )
			return special;

		if ( FormatSmall( value, decimals ) is { } small )
			return small;

		var size = Math.Abs( value );
		var (_, exponent) = Round( size, 1, false );
		var (digits, place) = Round( size, exponent + 1 + decimals );

		// leaves at least a zero before the point
		if ( place < 0 || digits == "" )
			(digits, place) = (new string( '0', decimals + 1 - digits.Length ) + digits, 0);

		return (double.IsNegative( value ) ? "-" : "") + PlacePoint( digits, place );
	}

	// returns the same as above without working out every digit, or null for numbers too large or too close to halfway for that
	private static string FormatSmall( double value, int decimals )
	{
		if ( decimals > MOST_QUICK_DECIMALS )
			return null;

		var scale = 1L;

		for ( var i = 0; i < decimals; i++ )
		{
			scale *= 10;
		}

		var scaled = Math.Abs( value ) * scale;

		if ( scaled > MOST_QUICK )
			return null;

		var whole = (long)scaled;
		var rest = scaled - whole;

		if ( Math.Abs( rest - 0.5 ) < CLOSE )
			return null;

		if ( rest > 0.5 )
			whole++;

		var sign = double.IsNegative( value ) ? "-" : "";
		var text = (whole / scale).ToString( CultureInfo.InvariantCulture );
		return decimals == 0 ? sign + text : $"{sign}{text}.{(whole % scale).ToString( CultureInfo.InvariantCulture ).PadLeft( decimals, '0' )}";
	}

	// returns a number the way c's %e does
	public static string FormatScientific( double value, int decimals )
	{
		if ( FormatSpecial( value ) is { } special )
			return special;

		var (digits, exponent) = value == 0 ? (new string( '0', decimals + 1 ), 0) : Round( Math.Abs( value ), decimals + 1 );
		return (double.IsNegative( value ) ? "-" : "") + PlacePoint( digits, 0 ) + FormatExponent( exponent );
	}

	// returns the first digits of a positive number and the power of ten of the first one
	// luajit rounds a half up, which c# does not
	private static (string Digits, int Exponent) Round( double value, int count, bool is_rounded = true )
	{
		var text = value.ToString( $"E{Math.Max( 0, count ) + EXTRA_DIGITS}", CultureInfo.InvariantCulture );
		var split = text.IndexOf( 'E' );
		var exponent = int.Parse( text.AsSpan( split + 1 ), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture );

		if ( count < 0 )
			return ("", exponent);

		var digits = (text[..1] + text[2..split]).ToCharArray();
		var kept = digits[..count];

		if ( !is_rounded || digits[count] < '5' )
			return (new string( kept ), exponent);

		for ( var i = count - 1; i >= 0; i-- )
		{
			if ( kept[i] != '9' )
			{
				kept[i]++;
				return (new string( kept ), exponent);
			}

			kept[i] = '0';
		}

		// every digit carried over, as in 9.99 to 10.0
		return ("1" + new string( kept ), exponent + 1);
	}

	// puts a point after the digit for ones, where the first digit is for a power of ten
	private static string PlacePoint( string digits, int exponent )
	{
		if ( exponent < 0 )
			return "0." + new string( '0', -exponent - 1 ) + digits;

		return digits.Length <= exponent + 1 ? digits.PadRight( exponent + 1, '0' ) : digits[..(exponent + 1)] + "." + digits[(exponent + 1)..];
	}

	private static string FormatExponent( int exponent )
	{
		return $"e{(exponent < 0 ? '-' : '+')}{Math.Abs( exponent ):00}";
	}

	private static string FormatSpecial( double value )
	{
		if ( double.IsNaN( value ) )
			return "nan";

		return double.IsInfinity( value ) ? value > 0 ? "inf" : "-inf" : null;
	}

	// returns true and the value if the text is a number, ignoring spaces around it
	public static bool TryParse( string text, out double value )
	{
		var span = text.AsSpan().Trim( " \t\n\v\f\r" );
		var is_negative = span.Length > 0 && span[0] == '-';

		if ( span.Length > 0 && span[0] is '-' or '+' )
			span = span[1..];

		var is_number = TryParsePositive( span, out value );

		if ( is_negative )
			value = -value;

		return is_number;
	}

	private static bool TryParsePositive( ReadOnlySpan<char> text, out double value )
	{
		value = 0;

		if ( text.Length == 0 )
			return false;

		if ( text.Length > 2 && text[0] == '0' && text[1] is 'x' or 'X' )
			return TryParseHex( text[2..], out value );

		if ( text.Length > 2 && text[0] == '0' && text[1] is 'b' or 'B' )
			return TryParseWhole( text[2..], 2, out value );

		return (char.IsAsciiDigit( text[0] ) || text[0] == '.') && double.TryParse( text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value );
	}

	// returns true and the value if the text is whole digits in a base from 2 to 36
	public static bool TryParseWhole( ReadOnlySpan<char> text, int number_base, out double value )
	{
		value = 0;

		foreach ( var letter in text )
		{
			var digit = GetDigit( letter );

			if ( digit < 0 || digit >= number_base )
				return false;

			value = value * number_base + digit;
		}

		return text.Length > 0;
	}

	// reads hex digits with an optional fraction and power of two
	private static bool TryParseHex( ReadOnlySpan<char> text, out double value )
	{
		value = 0;
		var power = text.IndexOfAny( 'p', 'P' );
		var exponent = 0;

		if ( power >= 0 && !int.TryParse( text[(power + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent ) )
			return false;

		var digits = power >= 0 ? text[..power] : text;
		var point = digits.IndexOf( '.' );

		if ( point < 0 )
		{
			if ( !TryParseWhole( digits, 16, out value ) )
				return false;
		}
		else
		{
			var all = new StringBuilder().Append( digits[..point] ).Append( digits[(point + 1)..] ).ToString();

			if ( !TryParseWhole( all, 16, out value ) )
				return false;

			exponent -= 4 * (digits.Length - point - 1);
		}

		value *= Math.Pow( 2, exponent );
		return true;
	}

	// returns the value of a digit in any base up to 36, or -1
	public static int GetDigit( char letter )
	{
		if ( char.IsAsciiDigit( letter ) )
			return letter - '0';

		return char.IsAsciiLetter( letter ) ? char.ToLowerInvariant( letter ) - 'a' + 10 : -1;
	}
}
