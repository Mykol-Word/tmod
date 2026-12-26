using System;
using System.Globalization;
using System.Text;

// the part of sqlite that addons use: single tables with conditions, sorting and simple totals
public sealed class SqlDatabase
{
	private const string MASTER = "sqlite_master";
	private const string DATE = "yyyy-MM-dd";
	private const string TIME = "HH:mm:ss";
	private const double MAX_SECONDS = 1e11;
	private const double MAX_CHANGE = 1e4;

	private readonly Dictionary<string, SqlTable> tables = new( StringComparer.OrdinalIgnoreCase );
	private List<string> words;
	private int at;

	public IReadOnlyCollection<SqlTable> Tables => tables.Values;

	// raised after a query changes something
	public event Action OnChanged;

	public void Add( SqlTable table )
	{
		tables[table.Name] = table;
	}

	// runs every query in the text and returns the rows of the last one, throwing if one makes no sense
	public List<List<(string Name, object Value)>> Run( string text )
	{
		var result = new List<List<(string, object)>>();
		words = SqlLexer.Read( text );
		at = 0;

		while ( at < words.Count )
		{
			if ( TrySkip( ";" ) )
				continue;

			result = RunNext();

			if ( at < words.Count )
				Expect( ";" );
		}

		return result;
	}

	private List<List<(string, object)>> RunNext()
	{
		var word = Next().ToUpperInvariant();

		if ( word == "SELECT" )
			return Select();

		switch ( word )
		{
			case "CREATE":
				Create();
				break;
			case "DROP":
				Drop();
				break;
			case "INSERT":
			case "REPLACE":
				Insert( word == "REPLACE" );
				break;
			case "UPDATE":
				Update();
				break;
			case "DELETE":
				Delete();
				break;
			case "ALTER":
				Alter();
				break;
			case "BEGIN" or "COMMIT" or "END" or "PRAGMA" or "VACUUM":
				SkipRest();
				return new();
			default:
				throw new SqlException( $"near \"{word}\": not supported" );
		}

		OnChanged?.Invoke();
		return new();
	}

	private void Create()
	{
		if ( TrySkip( "UNIQUE" ) || Is( "INDEX" ) )
		{
			// they only make queries faster
			SkipRest();
			return;
		}

		TrySkip( "TEMPORARY" );
		TrySkip( "TEMP" );
		Expect( "TABLE" );
		var is_optional = TrySkip( "IF" );

		if ( is_optional )
		{
			Expect( "NOT" );
			Expect( "EXISTS" );
		}

		var table = new SqlTable { Name = SqlLexer.Unquote( Next() ) };
		Expect( "(" );

		do
		{
			ReadColumn( table );
		}
		while ( TrySkip( "," ) );

		Expect( ")" );
		SkipRest();

		if ( !tables.TryAdd( table.Name, table ) && !is_optional )
			throw new SqlException( $"table {table.Name} already exists" );
	}

	// reads a column, or a key made of several
	private void ReadColumn( SqlTable table )
	{
		if ( TrySkip( "CONSTRAINT" ) )
			Next();

		if ( Is( "PRIMARY" ) || Is( "UNIQUE" ) )
		{
			if ( Next().Equals( "PRIMARY", StringComparison.OrdinalIgnoreCase ) )
				Expect( "KEY" );

			table.Key.AddRange( ReadNames() );
			return;
		}

		var name = SqlLexer.Unquote( Next() );
		var is_integer = Is( "INTEGER" );
		var depth = 0;
		table.Columns.Add( name );

		while ( depth > 0 || !Is( "," ) && !Is( ")" ) )
		{
			if ( TrySkip( "DEFAULT" ) )
			{
				table.Defaults[name] = ReadDefault();
				continue;
			}

			var word = Next().ToUpperInvariant();
			depth += word == "(" ? 1 : word == ")" ? -1 : 0;

			if ( word is not ("PRIMARY" or "UNIQUE") )
				continue;

			table.Key.Add( name );

			if ( word == "PRIMARY" && is_integer )
				table.Counter = name;
		}
	}

	private List<string> ReadNames()
	{
		var names = new List<string>();
		Expect( "(" );

		do
		{
			names.Add( SqlLexer.Unquote( Next() ) );
		}
		while ( TrySkip( "," ) );

		Expect( ")" );
		return names;
	}

	private void Drop()
	{
		if ( !TrySkip( "TABLE" ) )
		{
			SkipRest();
			return;
		}

		var is_optional = TrySkip( "IF" );

		if ( is_optional )
			Expect( "EXISTS" );

		var name = SqlLexer.Unquote( Next() );

		if ( !tables.Remove( name ) && !is_optional )
			throw new SqlException( $"no such table: {name}" );
	}

	private void Alter()
	{
		Expect( "TABLE" );
		var table = FindTable( Next() );

		if ( TrySkip( "RENAME" ) )
		{
			Expect( "TO" );
			tables.Remove( table.Name );
			var renamed = new SqlTable { Name = SqlLexer.Unquote( Next() ), Columns = table.Columns, Key = table.Key, Counter = table.Counter, Defaults = table.Defaults, Rows = table.Rows };
			tables[renamed.Name] = renamed;
			return;
		}

		Expect( "ADD" );
		TrySkip( "COLUMN" );
		var name = SqlLexer.Unquote( Next() );
		table.Columns.Add( name );

		while ( at < words.Count && !Is( ";" ) )
		{
			if ( TrySkip( "DEFAULT" ) )
				table.Defaults[name] = ReadDefault();
			else
				Next();
		}

		for ( var i = 0; i < table.Rows.Count; i++ )
		{
			table.Rows[i] = [.. table.Rows[i], table.Defaults.GetValueOrDefault( name )];
		}
	}

	private void Insert( bool replaces )
	{
		var ignores = false;

		if ( TrySkip( "OR" ) )
		{
			replaces = Is( "REPLACE" );
			ignores = Is( "IGNORE" );
			Next();
		}

		Expect( "INTO" );
		var table = FindTable( Next() );
		var places = Is( "(" ) ? ReadNames().Select( table.Find ).ToArray() : Enumerable.Range( 0, table.Columns.Count ).ToArray();
		Expect( "VALUES" );

		do
		{
			var row = table.Columns.Select( column => table.Defaults.GetValueOrDefault( column ) is string text ? GetNow( text ) ?? text : table.Defaults.GetValueOrDefault( column ) ).ToArray();
			Expect( "(" );

			for ( var i = 0; i < places.Length; i++ )
			{
				if ( i > 0 )
					Expect( "," );

				row[places[i]] = ReadExpression( null, null );
			}

			Expect( ")" );
			AddRow( table, row, replaces, ignores );
		}
		while ( TrySkip( "," ) );
	}

	private static void AddRow( SqlTable table, object[] row, bool replaces, bool ignores )
	{
		if ( table.Counter is not null && row[table.Find( table.Counter )] is null )
			row[table.Find( table.Counter )] = table.Rows.Select( other => ToNumber( other[table.Find( table.Counter )] ) ).DefaultIfEmpty( 0 ).Max() + 1;

		if ( table.FindSame( row ) is { } same )
		{
			if ( ignores )
				return;

			if ( !replaces )
				throw new SqlException( $"UNIQUE constraint failed: {string.Join( ", ", table.Key.Select( key => $"{table.Name}.{key}" ) )}" );

			table.Rows.Remove( same );
		}

		table.Rows.Add( row );
	}

	private void Update()
	{
		if ( TrySkip( "OR" ) )
			Next();

		var table = FindTable( Next() );
		Expect( "SET" );
		var changes = new List<(int Place, int Words)>();

		do
		{
			var place = table.Find( Next() );
			Expect( "=" );
			changes.Add( (place, at) );

			// walks over the value to find what follows, which is worked out for each row later
			ReadExpression( table, table.Rows.FirstOrDefault() ?? new object[table.Columns.Count] );
		}
		while ( TrySkip( "," ) );

		var rows = ReadWhere( table );
		var end = at;

		foreach ( var row in rows )
		{
			var values = new List<object>();

			foreach ( var change in changes )
			{
				at = change.Words;
				values.Add( ReadExpression( table, row ) );
			}

			for ( var i = 0; i < values.Count; i++ )
			{
				row[changes[i].Place] = values[i];
			}
		}

		at = end;
	}

	private void Delete()
	{
		Expect( "FROM" );
		var table = FindTable( Next() );
		var rows = ReadWhere( table ).ToHashSet();
		table.Rows.RemoveAll( rows.Contains );
	}

	private List<List<(string, object)>> Select()
	{
		var is_distinct = TrySkip( "DISTINCT" );
		var first = at;

		// the table comes after the columns that need it
		while ( at < words.Count && !Is( "FROM" ) && !Is( ";" ) )
		{
			at++;
		}

		var table = TrySkip( "FROM" ) ? FindTable( Next() ) : new SqlTable { Rows = { Array.Empty<object>() } };
		var rows = ReadWhere( table );

		if ( TrySkip( "ORDER" ) )
			rows = Sort( table, rows );

		if ( Is( "GROUP" ) || Is( "JOIN" ) || Is( "INNER" ) || Is( "LEFT" ) || Is( "UNION" ) || Is( "," ) )
			throw new SqlException( $"near \"{words[at]}\": not supported" );

		var (limit, skipped) = ReadLimit( table );
		var end = at;
		var result = new List<List<(string, object)>>();
		at = first;

		if ( IsTotal() )
		{
			result.Add( ReadTotals( table, rows ) );
		}
		else
		{
			foreach ( var row in rows.Skip( skipped ).Take( limit ) )
			{
				at = first;
				result.Add( ReadColumns( table, row ) );
			}
		}

		at = end;
		return is_distinct ? result.DistinctBy( row => string.Join( '\0', row.Select( pair => pair.Item2 ) ) ).ToList() : result;
	}

	private (int Limit, int Skipped) ReadLimit( SqlTable table )
	{
		if ( !TrySkip( "LIMIT" ) )
			return (int.MaxValue, 0);

		var limit = (int)ToNumber( ReadValue( table, null ) );

		if ( TrySkip( "," ) )
			return ((int)ToNumber( ReadValue( table, null ) ), limit);

		return (limit < 0 ? int.MaxValue : limit, TrySkip( "OFFSET" ) ? (int)ToNumber( ReadValue( table, null ) ) : 0);
	}

	private List<object[]> Sort( SqlTable table, List<object[]> rows )
	{
		Expect( "BY" );
		var sorted = rows.OrderBy( row => 0 );

		do
		{
			var start = at;
			ReadExpression( table, rows.FirstOrDefault() ?? new object[table.Columns.Count] );
			var end = at;
			var keys = rows.ToDictionary( row => row, row =>
			{
				at = start;
				return ReadExpression( table, row );
			} );
			at = end;
			var is_descending = TrySkip( "DESC" );
			TrySkip( "ASC" );
			var comparer = Comparer<object>.Create( Compare );
			sorted = is_descending ? sorted.ThenByDescending( row => keys[row], comparer ) : sorted.ThenBy( row => keys[row], comparer );
		}
		while ( TrySkip( "," ) );

		return sorted.ToList();
	}

	private List<(string, object)> ReadColumns( SqlTable table, object[] row )
	{
		var result = new List<(string, object)>();

		do
		{
			if ( TrySkip( "*" ) )
			{
				result.AddRange( table.Columns.Select( ( column, i ) => (column, row[i]) ) );
				continue;
			}

			var start = at;
			var value = ReadExpression( table, row );
			result.Add( (ReadAlias( start ), value) );
		}
		while ( TrySkip( "," ) );

		return result;
	}

	// returns the name of the result that was just read
	private string ReadAlias( int start )
	{
		var name = string.Concat( words.Skip( start ).Take( at - start ) );
		return TrySkip( "AS" ) ? SqlLexer.Unquote( Next() ) : SqlLexer.Unquote( name );
	}

	// returns true if the query asks for a number about all rows
	private bool IsTotal()
	{
		return at + 1 < words.Count && words[at + 1] == "(" && words[at].ToUpperInvariant() is "COUNT" or "SUM" or "MAX" or "MIN" or "AVG" or "TOTAL";
	}

	private List<(string, object)> ReadTotals( SqlTable table, List<object[]> rows )
	{
		var result = new List<(string, object)>();

		do
		{
			if ( !IsTotal() )
				throw new SqlException( "totals beside columns are not supported" );

			var start = at;
			var kind = Next().ToUpperInvariant();
			Expect( "(" );
			TrySkip( "DISTINCT" );
			var place = TrySkip( "*" ) ? -1 : table.Find( SqlLexer.Unquote( Next() ) );
			Expect( ")" );
			var values = rows.Select( row => place < 0 ? 1.0 : row[place] ).Where( value => value is not null ).ToList();
			var comparer = Comparer<object>.Create( Compare );

			result.Add( (ReadAlias( start ), kind switch
			{
				"COUNT" => (double)values.Count,
				"MAX" => values.Max( comparer ),
				"MIN" => values.Min( comparer ),
				"AVG" => values.Count > 0 ? values.Average( ToNumber ) : null,
				_ => values.Count > 0 || kind == "TOTAL" ? values.Sum( ToNumber ) : null
			}) );
		}
		while ( TrySkip( "," ) );

		return result;
	}

	// returns the rows a condition leaves, or all if there is none
	private List<object[]> ReadWhere( SqlTable table )
	{
		if ( !TrySkip( "WHERE" ) )
			return table.Rows.ToList();

		var start = at;
		ReadExpression( table, new object[table.Columns.Count] );
		var end = at;
		var rows = table.Rows.Where( row =>
		{
			at = start;
			return IsTrue( ReadExpression( table, row ) );
		} ).ToList();
		at = end;
		return rows;
	}

	private object ReadExpression( SqlTable table, object[] row )
	{
		var value = ReadBoth( table, row );

		while ( TrySkip( "OR" ) )
		{
			var other = ReadBoth( table, row );
			value = ToValue( IsTrue( value ) || IsTrue( other ) );
		}

		return value;
	}

	private object ReadBoth( SqlTable table, object[] row )
	{
		var value = ReadComparison( table, row );

		while ( TrySkip( "AND" ) )
		{
			var other = ReadComparison( table, row );
			value = ToValue( IsTrue( value ) && IsTrue( other ) );
		}

		return value;
	}

	private object ReadComparison( SqlTable table, object[] row )
	{
		if ( TrySkip( "NOT" ) )
			return ToValue( !IsTrue( ReadComparison( table, row ) ) );

		var value = ReadSum( table, row );

		if ( TrySkip( "IS" ) )
		{
			var is_not = TrySkip( "NOT" );
			return ToValue( Compare( value, ReadSum( table, row ) ) == 0 != is_not );
		}

		var is_negated = TrySkip( "NOT" );

		if ( TrySkip( "LIKE" ) )
			return ToValue( IsLike( ToText( value ), ToText( ReadSum( table, row ) ) ) != is_negated );

		if ( TrySkip( "BETWEEN" ) )
		{
			var low = ReadSum( table, row );
			Expect( "AND" );
			return ToValue( Compare( value, low ) >= 0 && Compare( value, ReadSum( table, row ) ) <= 0 != is_negated );
		}

		if ( TrySkip( "IN" ) )
		{
			var is_found = false;
			Expect( "(" );

			do
			{
				is_found |= Compare( value, ReadSum( table, row ) ) == 0;
			}
			while ( TrySkip( "," ) );

			Expect( ")" );
			return ToValue( is_found != is_negated );
		}

		if ( at >= words.Count || words[at] is not ("=" or "==" or "!=" or "<>" or "<" or ">" or "<=" or ">=") )
			return value;

		var sign = Next();
		var other = ReadSum( table, row );

		if ( value is null || other is null )
			return null;

		var order = Compare( value, other );
		return ToValue( sign switch
		{
			"=" or "==" => order == 0,
			"!=" or "<>" => order != 0,
			"<" => order < 0,
			">" => order > 0,
			"<=" => order <= 0,
			_ => order >= 0
		} );
	}

	private object ReadSum( SqlTable table, object[] row )
	{
		var value = ReadProduct( table, row );

		while ( at < words.Count && words[at] is "+" or "-" or "||" )
		{
			var sign = Next();
			var other = ReadProduct( table, row );
			value = sign == "||" ? ToText( value ) + ToText( other ) : ToNumber( value ) + (sign == "+" ? 1 : -1) * ToNumber( other );
		}

		return value;
	}

	private object ReadProduct( SqlTable table, object[] row )
	{
		var value = ReadValue( table, row );

		while ( at < words.Count && words[at] is "*" or "/" or "%" )
		{
			var sign = Next();
			var other = ToNumber( ReadValue( table, row ) );
			value = sign == "*" ? ToNumber( value ) * other : other == 0 ? null : sign == "/" ? ToNumber( value ) / other : ToNumber( value ) % other;
		}

		return value;
	}

	// reads a number, text, column, function or something in brackets
	private object ReadValue( SqlTable table, object[] row )
	{
		var word = Next();

		if ( word == "(" )
		{
			var inner = ReadExpression( table, row );
			Expect( ")" );
			return inner;
		}

		if ( word == "-" )
			return -ToNumber( ReadValue( table, row ) );

		if ( word[0] == '\'' )
			return SqlLexer.Unquote( word );

		if ( char.IsAsciiDigit( word[0] ) )
			return double.TryParse( word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) ? number : throw new SqlException( $"unrecognized token: \"{word}\"" );

		if ( word.Equals( "NULL", StringComparison.OrdinalIgnoreCase ) )
			return null;

		if ( GetNow( word ) is { } now )
			return now;

		if ( Is( "(" ) )
			return CallFunction( word.ToUpperInvariant(), table, row );

		// a column may come after its table's name
		if ( TrySkip( "." ) )
			word = Next();

		// text in double quotes that names no column is just text
		if ( word[0] == '"' && (table is null || !table.Columns.Contains( SqlLexer.Unquote( word ), StringComparer.OrdinalIgnoreCase )) )
			return SqlLexer.Unquote( word );

		return row?[table.Find( SqlLexer.Unquote( word ) )] ?? (row is null ? throw new SqlException( $"no such column: {word}" ) : null);
	}

	private object CallFunction( string name, SqlTable table, object[] row )
	{
		var values = new List<object>();
		Expect( "(" );

		while ( !TrySkip( ")" ) )
		{
			values.Add( ReadExpression( table, row ) );
			TrySkip( "," );
		}

		return (name, values.Count) switch
		{
			("LOWER", 1) => ToText( values[0] ).ToLowerInvariant(),
			("UPPER", 1) => ToText( values[0] ).ToUpperInvariant(),
			("LENGTH", 1) => (double)ToText( values[0] ).Length,
			("ABS", 1) => Math.Abs( ToNumber( values[0] ) ),
			("RANDOM", 0) => (double)Random.Shared.NextInt64( -1L << 52, 1L << 52 ),
			("STRFTIME", _) => ReadTime( values.Skip( 1 ) ) is { } time ? Format( ToText( values[0] ), time ) : null,
			("DATETIME", _) => ReadTime( values )?.ToString( $"{DATE} {TIME}", CultureInfo.InvariantCulture ),
			("DATE", _) => ReadTime( values )?.ToString( DATE, CultureInfo.InvariantCulture ),
			("TIME", _) => ReadTime( values )?.ToString( TIME, CultureInfo.InvariantCulture ),
			("IFNULL" or "COALESCE", _) => values.Find( value => value is not null ),
			_ => throw new SqlException( $"no such function: {name}" )
		};
	}

	// returns a column's usual value, where a word for the time is kept as it is until a row needs it
	private object ReadDefault()
	{
		return GetNow( words[at] ) is null ? ReadValue( null, null ) : Next();
	}

	// returns the time that one of sqlite's words for it stands for, or null for any other word
	private static string GetNow( string word )
	{
		var format = word.ToUpperInvariant() switch
		{
			"CURRENT_TIMESTAMP" => $"{DATE} {TIME}",
			"CURRENT_DATE" => DATE,
			"CURRENT_TIME" => TIME,
			_ => null
		};
		return format is null ? null : DateTime.UtcNow.ToString( format, CultureInfo.InvariantCulture );
	}

	// returns a time from text or seconds and changes to it like "+1 day", or null if it is not one
	private static DateTime? ReadTime( IEnumerable<object> values )
	{
		var words = values.Select( ToText ).ToList();
		var text = words.FirstOrDefault( "now" );
		DateTime time;

		if ( text.Equals( "now", StringComparison.OrdinalIgnoreCase ) )
			time = DateTime.UtcNow;
		else if ( words.Contains( "unixepoch" ) && double.TryParse( text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds ) && Math.Abs( seconds ) < MAX_SECONDS )
			time = DateTime.UnixEpoch.AddSeconds( seconds );
		else if ( !DateTime.TryParse( text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time ) )
			return null;

		foreach ( var change in words.Skip( 1 ) )
		{
			var parts = change.Split( ' ', StringSplitOptions.RemoveEmptyEntries );

			if ( parts.Length != 2 || !double.TryParse( parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount ) || Math.Abs( amount ) > MAX_CHANGE )
				continue;

			time = parts[1].TrimEnd( 's' ).ToLowerInvariant() switch
			{
				"second" => time.AddSeconds( amount ),
				"minute" => time.AddMinutes( amount ),
				"hour" => time.AddHours( amount ),
				"day" => time.AddDays( amount ),
				"month" => time.AddMonths( (int)amount ),
				"year" => time.AddYears( (int)amount ),
				_ => time
			};
		}

		return time;
	}

	// returns a time as text, in sqlite's way of saying how
	private static string Format( string format, DateTime time )
	{
		var result = new StringBuilder();

		for ( var i = 0; i < format.Length; i++ )
		{
			if ( format[i] != '%' || i + 1 == format.Length )
			{
				result.Append( format[i] );
				continue;
			}

			result.Append( format[++i] switch
			{
				'Y' => time.ToString( "yyyy", CultureInfo.InvariantCulture ),
				'm' => time.ToString( "MM", CultureInfo.InvariantCulture ),
				'd' => time.ToString( "dd", CultureInfo.InvariantCulture ),
				'H' => time.ToString( "HH", CultureInfo.InvariantCulture ),
				'M' => time.ToString( "mm", CultureInfo.InvariantCulture ),
				'S' => time.ToString( "ss", CultureInfo.InvariantCulture ),
				'f' => time.ToString( "ss.fff", CultureInfo.InvariantCulture ),
				's' => $"{new DateTimeOffset( time, TimeSpan.Zero ).ToUnixTimeSeconds()}",
				'j' => $"{time.DayOfYear:000}",
				'w' => $"{(int)time.DayOfWeek}",
				'%' => "%",
				var other => throw new SqlException( $"unknown time format: %{other}" )
			} );
		}

		return result.ToString();
	}

	// returns a table, where the master one lists the others
	private SqlTable FindTable( string word )
	{
		var name = SqlLexer.Unquote( word );

		if ( name.Equals( MASTER, StringComparison.OrdinalIgnoreCase ) )
			return new SqlTable { Name = MASTER, Columns = { "type", "name", "tbl_name" }, Rows = tables.Values.Select( table => new object[] { "table", table.Name, table.Name } ).ToList() };

		return tables.GetValueOrDefault( name ) ?? throw new SqlException( $"no such table: {name}" );
	}

	private bool Is( string word )
	{
		return at < words.Count && words[at].Equals( word, StringComparison.OrdinalIgnoreCase );
	}

	private bool TrySkip( string word )
	{
		if ( !Is( word ) )
			return false;

		at++;
		return true;
	}

	private void Expect( string word )
	{
		if ( !TrySkip( word ) )
			throw new SqlException( at < words.Count ? $"near \"{words[at]}\": syntax error" : "incomplete input" );
	}

	private string Next()
	{
		return at < words.Count ? words[at++] : throw new SqlException( "incomplete input" );
	}

	private void SkipRest()
	{
		while ( at < words.Count && !Is( ";" ) )
		{
			at++;
		}
	}

	private static object ToValue( bool value )
	{
		return value ? 1.0 : 0.0;
	}

	private static bool IsTrue( object value )
	{
		return value is not null && ToNumber( value ) != 0;
	}

	private static double ToNumber( object value )
	{
		return value is double number ? number : double.TryParse( value as string, NumberStyles.Float, CultureInfo.InvariantCulture, out number ) ? number : 0;
	}

	// returns the text of a value, which is empty for null
	public static string ToText( object value )
	{
		return value is double number ? LuaNumber.Format( number ) : value as string ?? "";
	}

	// orders null before numbers before text, where text that reads as a number counts as one beside numbers
	private static int Compare( object a, object b )
	{
		if ( a is null || b is null )
			return (a is null ? 0 : 1) - (b is null ? 0 : 1);

		if ( a is string left && b is string right )
			return string.CompareOrdinal( left, right );

		if ( a is string && !double.TryParse( (string)a, NumberStyles.Float, CultureInfo.InvariantCulture, out _ ) )
			return 1;

		if ( b is string && !double.TryParse( (string)b, NumberStyles.Float, CultureInfo.InvariantCulture, out _ ) )
			return -1;

		return ToNumber( a ).CompareTo( ToNumber( b ) );
	}

	// returns true if text fits a pattern where % stands for anything and _ for one letter
	private static bool IsLike( string text, string pattern )
	{
		var (i, k, star, resume) = (0, 0, -1, 0);

		while ( i < text.Length )
		{
			if ( k < pattern.Length && pattern[k] == '%' )
			{
				star = k++;
				resume = i;
			}
			else if ( k < pattern.Length && (pattern[k] == '_' || char.ToLowerInvariant( pattern[k] ) == char.ToLowerInvariant( text[i] )) )
			{
				i++;
				k++;
			}
			else if ( star >= 0 )
			{
				k = star + 1;
				i = ++resume;
			}
			else
			{
				return false;
			}
		}

		return pattern.AsSpan( k ).TrimStart( '%' ).IsEmpty;
	}
}
