using System;
using System.IO;
using System.Text;

// gmod's functions for valve's text format
public static class KeyValuesApi
{
	private const string DEFAULT_ROOT = "TableToKeyValues";
	private const int MAX_DEPTH = 64;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		api.Add( "util.KeyValuesToTable", call => call.Return( ToTable( Read( lua, call ), call[3].IsTrue ) ) );
		api.Add( "util.KeyValuesToTablePreserveOrder", call => call.Return( ToList( Read( lua, call ), call[3].IsTrue ) ) );
		api.Add( "util.TableToKeyValues", call =>
		{
			var output = new StringBuilder();
			Write( output, call.String( 2, DEFAULT_ROOT ), call.Table( 1 ), 0 );
			return call.Return( output.ToString() );
		} );
	}

	// returns the first block of the text a function was given, which is empty if there is none
	private static KeyValues Read( ClientLua lua, LuaCall call )
	{
		try
		{
			if ( KeyValues.Parse( call.String( 1 ), call[2].IsTrue ).Children.FirstOrDefault() is { Value: null } block )
				return block;
		}
		catch ( InvalidDataException error )
		{
			lua.Warn( $"{call.Function.Name}: {error.Message}" );
		}

		return new KeyValues();
	}

	private static LuaValue GetName( KeyValues entry, bool keeps_case )
	{
		return LuaNumber.TryParse( entry.Name, out var number ) ? number : keeps_case ? entry.Name : entry.Name.ToLowerInvariant();
	}

	private static LuaValue GetValue( string text )
	{
		return LuaNumber.TryParse( text, out var number ) ? number : text;
	}

	private static LuaTable ToTable( KeyValues block, bool keeps_case )
	{
		var table = new LuaTable();

		foreach ( var entry in block.Children )
		{
			table.Set( GetName( entry, keeps_case ), entry.Value is null ? ToTable( entry, keeps_case ) : GetValue( entry.Value ) );
		}

		return table;
	}

	private static LuaTable ToList( KeyValues block, bool keeps_case )
	{
		var list = new LuaTable();

		foreach ( var entry in block.Children )
		{
			list.Add( new LuaTable { ["Key"] = keeps_case ? entry.Name : entry.Name.ToLowerInvariant(), ["Value"] = entry.Value is null ? ToList( entry, keeps_case ) : GetValue( entry.Value ) } );
		}

		return list;
	}

	private static void Write( StringBuilder output, string name, LuaTable table, int depth )
	{
		if ( depth > MAX_DEPTH )
			throw new LuaException( "table contains itself" );

		LuaValue key = default;
		output.Append( '\t', depth ).Append( $"\"{name}\"\n" ).Append( '\t', depth ).Append( "{\n" );

		while ( table.Next( ref key, out var value ) )
		{
			if ( value.Table is { } inner )
				Write( output, key.ToString(), inner, depth + 1 );
			else if ( value.IsNumber || value.String is not null )
				output.Append( '\t', depth + 1 ).Append( $"\"{key}\"\t\t\"{value.ToString().Replace( "\"", "\\\"" )}\"\n" );
		}

		output.Append( '\t', depth ).Append( "}\n" );
	}
}
