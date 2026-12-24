using System;
using System.Globalization;
using System.Text;

// the parts of lua's os library that only tell the time, which are all gmod has
public static class LuaOsLibrary
{
	private static readonly DateTime START = DateTime.UtcNow;

	public static void Add( LuaRuntime runtime )
	{
		runtime.AddLibrary( "os",
			("clock", call => call.Return( (DateTime.UtcNow - START).TotalSeconds )),
			("date", GetDate),
			("difftime", call => call.Return( call.Number( 1 ) - call.Number( 2, 0 ) )),
			("time", GetTime) );
	}

	private static int GetTime( LuaCall call )
	{
		if ( call[1].IsNil )
			return call.Return( DateTimeOffset.UtcNow.ToUnixTimeSeconds() );

		var table = call.Table( 1 );

		double Read( string key, double? fallback )
		{
			return table[key].TryNumber( out var number ) ? Math.Truncate( number ) : fallback ?? throw new LuaException( $"field '{key}' missing in date table" );
		}

		// fields past their end carry over into the next one
		var months = Read( "month", null ) - 1;
		var date = new DateTime( (int)Math.Clamp( Read( "year", null ), 1, 9998 ), 1, 1, 0, 0, 0, DateTimeKind.Local )
			.AddMonths( (int)months ).AddDays( Read( "day", null ) - 1 ).AddHours( Read( "hour", 12 ) ).AddMinutes( Read( "min", 0 ) ).AddSeconds( Read( "sec", 0 ) );

		return call.Return( new DateTimeOffset( date ).ToUnixTimeSeconds() );
	}

	private static int GetDate( LuaCall call )
	{
		var format = call.String( 1, "%c" );
		var time = DateTimeOffset.FromUnixTimeSeconds( (long)call.Number( 2, DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) );
		var is_utc = format.StartsWith( '!' );
		var date = is_utc ? time.UtcDateTime : time.LocalDateTime;

		if ( is_utc )
			format = format[1..];

		if ( format.StartsWith( "*t" ) )
			return call.Return( MakeTable( date ) );

		var text = new StringBuilder();

		for ( var i = 0; i < format.Length; i++ )
		{
			if ( format[i] == '%' && i + 1 < format.Length )
				text.Append( Format( date, format[++i] ) );
			else
				text.Append( format[i] );
		}

		return call.Return( text.ToString() );
	}

	private static LuaTable MakeTable( DateTime date )
	{
		return new LuaTable
		{
			["year"] = date.Year,
			["month"] = date.Month,
			["day"] = date.Day,
			["hour"] = date.Hour,
			["min"] = date.Minute,
			["sec"] = date.Second,
			["wday"] = (int)date.DayOfWeek + 1,
			["yday"] = date.DayOfYear,
			["isdst"] = date.IsDaylightSavingTime()
		};
	}

	// returns what c's strftime puts for a letter
	private static string Format( DateTime date, char letter )
	{
		var custom = letter switch
		{
			'a' => "ddd",
			'A' => "dddd",
			'b' or 'h' => "MMM",
			'B' => "MMMM",
			'd' => "dd",
			'D' or 'x' => "MM/dd/yy",
			'F' => "yyyy-MM-dd",
			'H' => "HH",
			'I' => "hh",
			'm' => "MM",
			'M' => "mm",
			'p' => "tt",
			'r' => "hh:mm:ss tt",
			'R' => "HH:mm",
			'S' => "ss",
			'T' or 'X' => "HH:mm:ss",
			'y' => "yy",
			'Y' => "yyyy",
			_ => null
		};

		if ( custom is not null )
			return date.ToString( custom, CultureInfo.InvariantCulture );

		return letter switch
		{
			'c' => $"{Format( date, 'a' )} {Format( date, 'b' )} {date.Day,2} {Format( date, 'T' )} {date.Year}",
			'j' => $"{date.DayOfYear:000}",
			'w' => $"{(int)date.DayOfWeek}",
			'U' => $"{(date.DayOfYear + 6 - (int)date.DayOfWeek) / 7:00}",
			'W' => $"{(date.DayOfYear + 6 - ((int)date.DayOfWeek + 6) % 7) / 7:00}",
			'n' => "\n",
			't' => "\t",
			'z' => date.ToString( "zzz", CultureInfo.InvariantCulture ).Replace( ":", "" ),
			'%' => "%",
			_ => $"%{letter}"
		};
	}
}
