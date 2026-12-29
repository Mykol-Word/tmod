using System;

// one lua state: its globals, and everything running in it
public sealed class LuaRuntime
{
	private const int MAX_DEPTH = 190;
	private const long DEFAULT_LIMIT = 200_000_000;

	private readonly LuaTable[] metas = new LuaTable[(int)LuaType.Thread + 1];
	private int depth;
	private long budget;

	public LuaTable Globals { get; } = new();
	public LuaThread Main { get; }

	// the coroutine that is running, or the main thread
	public LuaThread Running { get; set; }

	// how many loops and calls lua can make before it is stopped, counted from each time the game calls it
	public long Limit { get; set; } = DEFAULT_LIMIT;

	// raised with each line lua prints
	public Action<string> OnPrint { get; set; }

	// the functions that loops over tables call, which the interpreter does itself
	public LuaNative NextPair { get; }
	public LuaNative NextItem { get; }

	public LuaRuntime()
	{
		Main = new LuaThread( this, true );
		Running = Main;
		NextPair = MakeFunction( "next", LuaBaseLibrary.Next );
		NextItem = MakeFunction( "ipairs_aux", LuaBaseLibrary.NextItem );
		Globals["_G"] = Globals;
		LuaBaseLibrary.Add( this );
		LuaStringLibrary.Add( this );
		LuaTableLibrary.Add( this );
		LuaMathLibrary.Add( this );
		LuaBitLibrary.Add( this );
		LuaCoroutineLibrary.Add( this );
		LuaDebugLibrary.Add( this );
		LuaOsLibrary.Add( this );
	}

	// returns a file as a function that runs it, throwing if its source is malformed
	public LuaClosure Load( byte[] source, string file )
	{
		try
		{
			return new LuaClosure { Prototype = LuaCompiler.Compile( source, file ), Captures = Array.Empty<LuaValue>(), Environment = Globals };
		}
		catch ( LuaSyntaxException error )
		{
			error.File = file;
			throw;
		}
	}

	// returns a native function lua can call
	public LuaNative MakeFunction( string name, LuaCallback callback, LuaNativeKind kind = LuaNativeKind.Plain )
	{
		return new LuaNative( name, callback ) { Kind = kind, Environment = Globals };
	}

	// returns a native function that gives what a key of a value is, for a metatable's __index
	public LuaNative MakeGetter( LuaGetter getter )
	{
		return new LuaNative( "__index", call => call.Return( getter( call.Thread, call[1], call[2] ) ) ) { Getter = getter, Environment = Globals };
	}

	// adds a global table of native functions, returning it
	public LuaTable AddLibrary( string name, params (string Name, LuaCallback Callback)[] functions )
	{
		var library = Globals[name].Table;

		if ( library is null )
			Globals[name] = library = new LuaTable();

		foreach ( var function in functions )
		{
			library[function.Name] = MakeFunction( function.Name, function.Callback );
		}

		return library;
	}

	// calls a function and returns its first result, throwing what lua throws
	public LuaValue Call( in LuaValue function, params ReadOnlySpan<LuaValue> arguments )
	{
		return Running.Call( function, arguments );
	}

	// returns the metatable a value has, or null
	public LuaTable GetMeta( in LuaValue value )
	{
		return value.Reference switch
		{
			LuaTable table => table.Meta,
			LuaUserdata userdata => userdata.Meta,
			_ => metas[(int)value.Type]
		};
	}

	// changes the metatable of a value, or of everything of its type if it is neither a table nor userdata
	public void SetMeta( in LuaValue value, LuaTable meta )
	{
		if ( value.Table is { } table )
			table.Meta = meta;
		else if ( value.Reference is LuaUserdata userdata )
			userdata.Meta = meta;
		else
			metas[(int)value.Type] = meta;
	}

	// returns what a value's metatable does for an event, or nil
	public LuaValue GetEvent( in LuaValue value, LuaEvent name )
	{
		return GetMeta( value )?.GetEvent( name ) ?? default;
	}

	// returns the text tostring gives for a value
	public string ToText( in LuaValue value )
	{
		var handler = value.String is null ? GetEvent( value, LuaEvent.ToString ) : default;

		if ( handler.IsNil )
			return value.ToString();

		var text = Call( handler, value );
		return text.String?.Text ?? (text.IsNumber ? LuaNumber.Format( text.Number ) : throw new LuaException( "'tostring' must return a string to 'print'" ));
	}

	// counts work against the limit, throwing once it is used up
	public void Spend( long work = 1 )
	{
		budget -= work;

		if ( budget < 0 )
			throw new LuaTimeoutException();
	}

	// goes one call deeper into c#, throwing before that could exhaust its stack
	public void Enter()
	{
		if ( depth >= MAX_DEPTH )
			throw new LuaException( "C stack overflow" );

		if ( depth++ == 0 )
			budget = Limit;
	}

	public void Leave()
	{
		depth--;
	}
}
