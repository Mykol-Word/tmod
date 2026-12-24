// a table of the database lua keeps, whose values are numbers, text or null
public sealed class SqlTable
{
	public string Name { get; init; }
	public List<string> Columns { get; init; } = new();

	// the columns no two rows may agree on
	public List<string> Key { get; init; } = new();

	// the column that numbers rows by itself, or null
	public string Counter { get; set; }
	public Dictionary<string, object> Defaults { get; init; } = new();
	public List<object[]> Rows { get; init; } = new();

	// returns the place of a column, throwing if there is none
	public int Find( string column )
	{
		var index = Columns.FindIndex( name => name.Equals( column, System.StringComparison.OrdinalIgnoreCase ) );
		return index >= 0 ? index : throw new SqlException( $"no such column: {column}" );
	}

	// returns the row that has the same key, or null
	public object[] FindSame( object[] row )
	{
		if ( Key.Count == 0 )
			return null;

		var places = Key.Select( Find ).ToArray();
		return Rows.Find( other => places.All( place => row[place] is not null && Equals( other[place], row[place] ) ) );
	}
}

// says what is wrong with a query, or not supported
public sealed class SqlException : System.Exception
{
	public SqlException( string message ) : base( message )
	{
	}
}
