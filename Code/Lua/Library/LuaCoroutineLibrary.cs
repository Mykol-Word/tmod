public static class LuaCoroutineLibrary
{
	public static void Add( LuaRuntime runtime )
	{
		var coroutine = runtime.AddLibrary( "coroutine",
			("create", call => call.Return( new LuaThread( call.Runtime, call.Callable( 1 ) ) )),
			("isyieldable", call => call.Return( call.Thread != call.Runtime.Main )),
			("resume", Resume),
			("running", call => call.Return( call.Thread == call.Runtime.Main ? LuaValue.Nil : call.Thread )),
			("status", call => call.Return( GetThread( call ).Status.ToString().ToLowerInvariant() )),
			("wrap", Wrap) );

		coroutine["yield"] = runtime.MakeFunction( "yield", null, LuaNativeKind.Yield );
	}

	private static LuaThread GetThread( LuaCall call )
	{
		return call[1].Reference as LuaThread ?? throw call.Fail( 1, "coroutine expected" );
	}

	private static int Resume( LuaCall call )
	{
		var thread = GetThread( call );

		try
		{
			LuaValue[] results = [true, .. thread.Resume( call.From( 2 ) )];
			return call.Return( results );
		}
		catch ( LuaException error )
		{
			return call.Return( false, error.Value );
		}
	}

	// gives a function that resumes a new coroutine and passes on its errors
	private static int Wrap( LuaCall call )
	{
		var thread = new LuaThread( call.Runtime, call.Callable( 1 ) );
		return call.Return( call.Runtime.MakeFunction( "wrap", inner => inner.Return( thread.Resume( inner.From( 1 ) ) ) ) );
	}
}
