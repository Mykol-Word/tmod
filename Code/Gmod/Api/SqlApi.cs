using System.Text.Json;

// gmod's sql library, whose database is kept between games
public sealed class SqlApi
{
	private const string SAVED = "sql.json";
	private const string ERROR_KEY = "m_strError";

	private sealed record SavedTable( string Name, List<string> Columns, List<string> Key, string Counter, Dictionary<string, JsonElement> Defaults, List<List<JsonElement>> Rows );

	private readonly ClientLua lua;
	private readonly SqlDatabase database = new();
	private bool is_changed;

	public SqlApi( ClientLua lua )
	{
		this.lua = lua;
		Load();
		database.OnChanged += () => is_changed = true;
		lua.Api.Add( "sql.Query", call => Query( call, false ) );
		lua.Api.Add( "sql.QueryTyped", call => Query( call, true ) );
	}

	// writes the database if anything in it changed
	public void Save()
	{
		if ( !is_changed )
			return;

		is_changed = false;
		lua.Settings.WriteText( SAVED, JsonSerializer.Serialize( database.Tables.Select( table => new { table.Name, table.Columns, table.Key, table.Counter, table.Defaults, table.Rows } ) ) );
	}

	private void Load()
	{
		if ( lua.Settings.ReadText( SAVED ) is not { } text )
			return;

		try
		{
			foreach ( var table in JsonSerializer.Deserialize<List<SavedTable>>( text ) )
			{
				database.Add( new SqlTable
				{
					Name = table.Name,
					Columns = table.Columns,
					Key = table.Key,
					Counter = table.Counter,
					Defaults = table.Defaults.ToDictionary( pair => pair.Key, pair => Read( pair.Value ) ),
					Rows = table.Rows.Select( row => row.Select( Read ).ToArray() ).ToList()
				} );
			}
		}
		catch ( JsonException error )
		{
			lua.Warn( $"the saved database is damaged: {error.Message}" );
		}
	}

	private static object Read( JsonElement value )
	{
		return value.ValueKind switch
		{
			JsonValueKind.Number => value.GetDouble(),
			JsonValueKind.String => value.GetString(),
			_ => null
		};
	}

	// gives the rows a query finds, nil if there are none, or false if it is wrong
	private int Query( LuaCall call, bool keeps_types )
	{
		List<List<(string Name, object Value)>> rows;

		try
		{
			rows = database.Run( call.String( 1 ) );
		}
		catch ( SqlException error )
		{
			call.Runtime.Globals["sql"].Table[ERROR_KEY] = error.Message;
			return call.Return( LuaValue.False );
		}

		if ( rows.Count == 0 )
			return call.Return( LuaValue.Nil );

		var result = new LuaTable();

		foreach ( var row in rows )
		{
			var table = new LuaTable();

			foreach ( var (name, value) in row )
			{
				table[name] = keeps_types && value is double number ? number : value is null ? keeps_types ? LuaValue.Nil : "NULL" : SqlDatabase.ToText( value );
			}

			result.Add( table );
		}

		return call.Return( result );
	}
}
