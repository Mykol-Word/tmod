using System;

// the functions lua has without a library name
public static class LuaBaseLibrary
{
	private const string VERSION = "Lua 5.1";

	public static void Add( LuaRuntime runtime )
	{
		var globals = runtime.AddLibrary( "_G",
			("assert", Assert),
			("collectgarbage", CollectGarbage),
			("error", Error),
			("gcinfo", call => call.Return( 0 )),
			("getfenv", GetEnvironment),
			("getmetatable", GetMeta),
			("ipairs", call => call.Return( call.Runtime.NextItem, call.Table( 1 ), 0 )),
			("newproxy", NewProxy),
			("pairs", call => call.Return( call.Runtime.NextPair, call.Table( 1 ) )),
			("print", Print),
			("rawequal", call => call.Return( call.Any( 1 ).Equals( call.Any( 2 ) ) )),
			("rawget", call => call.Return( call.Table( 1 ).Get( call.Any( 2 ) ) )),
			("rawset", RawSet),
			("select", Select),
			("setfenv", SetEnvironment),
			("setmetatable", SetMeta),
			("tonumber", ToNumber),
			("tostring", call => call.Return( call.Runtime.ToText( call.Any( 1 ) ) )),
			("type", call => call.Return( call.Any( 1 ).Reference is LuaUserdata userdata ? userdata.Kind : call[1].TypeName )),
			("unpack", Unpack) );

		globals["next"] = runtime.NextPair;
		globals["pcall"] = runtime.MakeFunction( "pcall", null, LuaNativeKind.ProtectedCall );
		globals["xpcall"] = runtime.MakeFunction( "xpcall", null, LuaNativeKind.HandledCall );
		globals["_VERSION"] = VERSION;
	}

	// gives the key and value after a key of a table
	public static int Next( LuaCall call )
	{
		var key = call[2];
		return call.Table( 1 ).Next( ref key, out var value ) ? call.Return( key, value ) : call.Return( LuaValue.Nil );
	}

	// gives the place and value after a place in a list
	public static int NextItem( LuaCall call )
	{
		var index = call.Number( 2 ) + 1;
		var value = call.Table( 1 ).Get( index );
		return value.IsNil ? call.Return( LuaValue.Nil ) : call.Return( index, value );
	}

	private static int Assert( LuaCall call )
	{
		if ( call.Any( 1 ).IsTrue )
			return call.Return( call.From( 1 ) );

		throw new LuaException( (LuaValue)call.String( 2, "assertion failed!" ) );
	}

	// answers as if there was never anything to collect, as c# does that by itself
	private static int CollectGarbage( LuaCall call )
	{
		return call.Return( 0 );
	}

	private static int Error( LuaCall call )
	{
		var value = call[1];
		var level = call.Integer( 2, 1 );

		if ( (value.String is not null || value.IsNumber) && level > 0 )
			value = call.Thread.GetPlace( level ) + value;

		throw new LuaException( value );
	}

	// returns the lua function an argument means, by itself or by how far out it is, or null if there is none
	private static LuaFunction FindFunction( LuaCall call, int index )
	{
		if ( call[index].Function is { } function )
			return function;

		var level = call.Integer( index, 1 );
		var frames = call.Thread.Frames;

		if ( level < 0 || level > frames.Length )
			throw call.Fail( index, "invalid level" );

		return level == 0 ? null : frames[^level].Closure;
	}

	private static int GetEnvironment( LuaCall call )
	{
		return call.Return( FindFunction( call, 1 )?.Environment ?? call.Runtime.Globals );
	}

	private static int SetEnvironment( LuaCall call )
	{
		var environment = call.Table( 2 );
		var function = FindFunction( call, 1 );

		if ( function is null )
			throw new LuaException( "'setfenv' cannot change environment of given object" );

		function.Environment = environment;
		return call.Return( function );
	}

	private static int GetMeta( LuaCall call )
	{
		var meta = call.Runtime.GetMeta( call.Any( 1 ) );

		if ( meta is null )
			return call.Return( LuaValue.Nil );

		var shown = meta.GetEvent( LuaEvent.MetaTable );
		return call.Return( shown.IsNil ? meta : shown );
	}

	private static int SetMeta( LuaCall call )
	{
		var table = call.Table( 1 );

		if ( call.Count < 2 || (!call[2].IsNil && call[2].Table is null) )
			throw call.Fail( 2, "nil or table expected" );

		if ( table.Meta is not null && !table.Meta.GetEvent( LuaEvent.MetaTable ).IsNil )
			throw new LuaException( "cannot change a protected metatable" );

		table.Meta = call[2].Table;
		return call.Return( table );
	}

	private static int NewProxy( LuaCall call )
	{
		var proxy = new LuaUserdata();

		if ( call[1].Reference is LuaUserdata other )
			proxy.Meta = other.Meta;
		else if ( call[1].IsTrue )
			proxy.Meta = new LuaTable();

		return call.Return( proxy );
	}

	private static int Print( LuaCall call )
	{
		var texts = new string[call.Count];

		for ( var i = 0; i < texts.Length; i++ )
		{
			texts[i] = call.Runtime.ToText( call[i + 1] );
		}

		call.Runtime.OnPrint?.Invoke( string.Join( '\t', texts ) );
		return call.Return();
	}

	private static int RawSet( LuaCall call )
	{
		call.Table( 1 ).Set( call.Any( 2 ), call.Any( 3 ) );
		return call.Return( call[1] );
	}

	private static int Select( LuaCall call )
	{
		if ( call[1].String is { Text: "#" } )
			return call.Return( call.Count - 1 );

		var index = call.Integer( 1 );

		if ( index < 0 )
			index += call.Count;

		if ( index < 1 )
			throw call.Fail( 1, "index out of range" );

		return call.Return( call.From( Math.Min( index, call.Count ) + 1 ) );
	}

	private static int ToNumber( LuaCall call )
	{
		var number_base = call.Integer( 2, 10 );
		double number;

		if ( number_base == 10 )
			return call.Return( call.Any( 1 ).TryNumber( out number ) ? number : LuaValue.Nil );

		if ( number_base < 2 || number_base > 36 )
			throw call.Fail( 2, "base out of range" );

		var text = call.String( 1 ).Trim();
		var is_negative = text.StartsWith( '-' );

		if ( is_negative )
			text = text[1..];

		if ( number_base == 16 && text.StartsWith( "0x", StringComparison.OrdinalIgnoreCase ) )
			text = text[2..];

		return call.Return( LuaNumber.TryParseWhole( text, number_base, out number ) ? is_negative ? -number : number : LuaValue.Nil );
	}

	private static int Unpack( LuaCall call )
	{
		var table = call.Table( 1 );
		var first = call.Integer( 2, 1 );
		var last = call.Integer( 3, table.Length );

		if ( first > last )
			return call.Return();

		if ( (long)last - first >= LuaTableLibrary.MAX_UNPACKED )
			throw new LuaException( "too many results to unpack" );

		var values = new LuaValue[last - first + 1];

		for ( var i = 0; i < values.Length; i++ )
		{
			values[i] = table.Get( first + i );
		}

		return call.Return( values );
	}
}
