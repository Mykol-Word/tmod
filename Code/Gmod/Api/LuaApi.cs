using System;

// where the functions of gmod's engine are given to lua, under the addresses its wiki lists them by
public sealed class LuaApi
{
	private const string GLOBAL = "Global";
	private static readonly LuaString BASE_CLASS = new( "MetaBaseClass" );

	private readonly HashSet<string> reported = new();
	private readonly Dictionary<string, LuaValue> missing = new();
	private readonly Dictionary<string, LuaTable> classes = new();
	private int last_class_id = 255;

	public LuaRuntime Runtime { get; }

	// the addresses of every function that only reports that it does not work here, which no script has replaced
	public IEnumerable<string> Missing => missing.Where( function => Get( function.Key ).Equals( function.Value ) ).Select( function => function.Key );

	// raised once for everything lua uses that does not work here
	public event Action<string> OnMissing;

	public LuaApi( LuaRuntime runtime )
	{
		Runtime = runtime;
	}

	// the number of the player's command that lua is running for, or 0 while it runs for something else
	public int Command { get; set; }

	// adds the function an address like "surface.DrawRect", "Global.CurTime" or "Entity:GetPos" stands for
	public void Add( string address, LuaCallback callback )
	{
		var (owner, name) = Split( address );
		owner[name] = Runtime.MakeFunction( name, callback );
	}

	// adds a class of engine objects, whose instances also have what its base has
	public LuaTable AddClass( string name, int id, string base_name = null )
	{
		var meta = GetClass( name );
		meta["MetaName"] = name;
		meta["MetaID"] = id;
		meta["__index"] = meta;

		if ( base_name is null )
			return meta;

		var parent = GetClass( base_name );
		meta["MetaBaseClass"] = parent;
		meta["__index"] = Runtime.MakeGetter( ( _, in _, in key ) => Find( meta, key ) );
		return meta;
	}

	// returns the metatable of a class, making it if there is none
	public LuaTable GetClass( string name )
	{
		if ( !classes.TryGetValue( name, out var meta ) )
			classes[name] = meta = new LuaTable();

		return meta;
	}

	// returns the metatable of a class, or null if there is none
	public LuaTable FindClass( string name )
	{
		return classes.GetValueOrDefault( name );
	}

	// makes a table lua filled itself the metatable of a new class
	public void Register( string name, LuaTable meta )
	{
		classes[name] = meta;

		if ( !meta["MetaName"].IsNil )
			return;

		meta["MetaName"] = name;
		meta["MetaID"] = ++last_class_id;
	}

	// returns what a class or one of its bases has under a key
	public static LuaValue Find( LuaTable meta, in LuaValue key )
	{
		for ( ; meta is not null; meta = meta.Get( BASE_CLASS ).Table )
		{
			var value = meta.Get( key );

			if ( !value.IsNil )
				return value;
		}

		return default;
	}

	// sets global numbers from lines of a name and a value
	public void AddConstants( string text )
	{
		foreach ( var line in ReadLines( text ) )
		{
			var (owner, name) = Split( line[0].Contains( '.' ) ? line[0] : $"{GLOBAL}.{line[0]}" );
			LuaNumber.TryParse( line[1], out var value );
			owner[name] = value;
		}
	}

	// makes every listed function that does not exist report that and give an empty value of the listed type
	public void AddMissing( string text )
	{
		foreach ( var line in ReadLines( text ) )
		{
			var address = line[0];
			var type = line.Length > 1 ? line[1] : "";
			var (owner, name) = Split( address );

			if ( !owner[name].IsNil )
				continue;

			Add( address, call =>
			{
				ReportMissing( address );
				return MakeEmpty( call, type );
			} );

			missing[address] = Get( address );
		}
	}

	// reports something that does not work here, the first time it is used
	public void ReportMissing( string name )
	{
		if ( reported.Add( name ) )
			OnMissing?.Invoke( name );
	}

	private LuaValue Get( string address )
	{
		var (owner, name) = Split( address );
		return owner[name];
	}

	// returns the table a function belongs in, and its name there
	private (LuaTable Owner, string Name) Split( string address )
	{
		var end = address.IndexOfAny( ['.', ':'] );
		var owner = address[..end];
		var name = address[(end + 1)..];

		if ( address[end] == ':' )
			return (GetClass( owner ), name);

		return (owner == GLOBAL ? Runtime.Globals : Runtime.AddLibrary( owner ), name);
	}

	private static IEnumerable<string[]> ReadLines( string text )
	{
		return text.Split( '\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ).Select( line => line.Split( ' ' ) );
	}

	private int MakeEmpty( LuaCall call, string type )
	{
		return type switch
		{
			"number" => call.Return( 0 ),
			"string" => call.Return( "" ),
			"boolean" => call.Return( LuaValue.False ),
			"table" => call.Return( new LuaTable() ),
			"Vector" => call.Return( VectorApi.Make( this, default ) ),
			"Angle" => call.Return( AngleApi.Make( this, default ) ),
			_ => call.Return()
		};
	}
}
