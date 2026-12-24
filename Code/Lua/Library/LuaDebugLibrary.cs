using System;

// what scripts can learn about the functions that are running
public static class LuaDebugLibrary
{
	public static void Add( LuaRuntime runtime )
	{
		runtime.AddLibrary( "debug",
			("getfenv", call => call.Return( call[1].Function?.Environment ?? (call[1].Reference as LuaUserdata)?.Environment ?? LuaValue.Nil )),
			("gethook", call => call.Return()),
			("getinfo", GetInfo),
			("getlocal", GetLocal),
			("getmetatable", call => call.Return( call.Runtime.GetMeta( call.Any( 1 ) ) )),
			("getregistry", call => call.Return( new LuaTable() )),
			("getupvalue", GetCapture),
			("setfenv", SetEnvironment),
			("sethook", call => call.Return()),
			("setmetatable", SetMeta),
			("setupvalue", SetCapture),
			("traceback", GetTraceback) );

		var jit = runtime.AddLibrary( "jit",
			("flush", call => call.Return()),
			("off", call => call.Return()),
			("on", call => call.Return()),
			("status", call => call.Return( true )) );

		jit["version"] = "LuaJIT 2.1.0-beta3";
		jit["version_num"] = 20100;
		jit["os"] = "Windows";
		jit["arch"] = "x64";
	}

	private static int GetInfo( LuaCall call )
	{
		// a thread can come first, but only the running one is looked at
		var index = call[1].Reference is LuaThread ? 2 : 1;
		var what = call.String( index + 1, "flnSu" );
		LuaFunction function = call[index].Function;
		LuaFrame frame = null;

		if ( function is null )
		{
			var level = call.Integer( index );
			var frames = call.Thread.Frames;

			if ( level < 0 || level > frames.Length )
				return call.Return( LuaValue.Nil );

			frame = level == 0 ? null : frames[^level];
			function = level == 0 ? call.Function : frame.Closure;
		}

		var info = new LuaTable();

		foreach ( var letter in what )
		{
			AddInfo( info, letter, function, frame, call );
		}

		return call.Return( info );
	}

	// adds what one letter asks for
	private static void AddInfo( LuaTable info, char letter, LuaFunction function, LuaFrame frame, LuaCall call )
	{
		var prototype = (function as LuaClosure)?.Prototype;

		switch ( letter )
		{
			case 'S':
				info["source"] = prototype is null ? "=[C]" : prototype.File.StartsWith( '[' ) ? prototype.File : "@" + prototype.File;
				info["short_src"] = prototype?.File ?? "[C]";
				info["what"] = prototype is null ? "C" : prototype.Line == 0 ? "main" : "Lua";
				info["linedefined"] = prototype?.Line ?? -1;
				info["lastlinedefined"] = prototype?.LastLine ?? -1;
				break;
			case 'l':
				info["currentline"] = frame?.Line ?? -1;
				break;
			case 'u':
				info["nups"] = prototype?.Captures.Length ?? 0;
				info["nparams"] = prototype?.ParameterCount ?? 0;
				info["isvararg"] = prototype?.IsVararg ?? true;
				break;
			case 'n':
				var name = prototype?.Name ?? (function as LuaNative)?.Name ?? "";
				var is_known = frame is not null && name != "" && prototype?.Line != 0;
				info["name"] = is_known ? name[(name.LastIndexOfAny( ['.', ':'] ) + 1)..] : LuaValue.Nil;
				info["namewhat"] = is_known ? "global" : "";
				break;
			case 'f':
				info["func"] = function is null ? LuaValue.Nil : function;
				break;
			case 'L' when prototype is not null:
				var lines = new LuaTable();

				foreach ( var line in prototype.Lines )
				{
					lines[line] = true;
				}

				info["activelines"] = lines;
				break;
			case '>':
				throw call.Fail( 2, "invalid option" );
		}
	}

	// gives a parameter's name and value, as the names of other locals are not kept
	private static int GetLocal( LuaCall call )
	{
		var index = call.Integer( 2 );

		if ( call[1].Reference is LuaClosure { Prototype: { } prototype } )
			return call.Return( index >= 1 && index <= prototype.ParameterCount ? prototype.ParameterNames[index - 1] : LuaValue.Nil );

		var level = call.Integer( 1 );
		var frames = call.Thread.Frames;

		if ( level < 0 || level > frames.Length )
			throw call.Fail( 1, "level out of range" );

		if ( level == 0 || frames[^level].Prototype is not { } running || index < 1 || index > running.ParameterCount )
			return call.Return( LuaValue.Nil );

		var value = call.Thread.Read( frames[^level].First + index - 1 );
		return call.Return( running.ParameterNames[index - 1], value.Reference is LuaCell cell ? cell.Value : value );
	}

	private static int GetCapture( LuaCall call )
	{
		var index = call.Integer( 2 ) - 1;

		if ( call.Callable( 1 ) is not LuaClosure closure || index < 0 || index >= closure.Captures.Length )
			return call.Return();

		return call.Return( closure.Prototype.CaptureNames[index], closure.Captures[index].Value );
	}

	private static int SetCapture( LuaCall call )
	{
		var index = call.Integer( 2 ) - 1;

		if ( call.Callable( 1 ) is not LuaClosure closure || index < 0 || index >= closure.Captures.Length )
			return call.Return();

		closure.Captures[index].Value = call.Any( 3 );
		return call.Return( closure.Prototype.CaptureNames[index] );
	}

	private static int SetEnvironment( LuaCall call )
	{
		var environment = call.Table( 2 );

		if ( call[1].Function is { } function )
			function.Environment = environment;
		else if ( call[1].Reference is LuaUserdata userdata )
			userdata.Environment = environment;
		else
			throw new LuaException( "'setfenv' cannot change environment of given object" );

		return call.Return( call[1] );
	}

	private static int SetMeta( LuaCall call )
	{
		if ( !call[2].IsNil && call[2].Table is null )
			throw call.Fail( 2, "nil or table expected" );

		call.Runtime.SetMeta( call[1], call[2].Table );
		return call.Return( call[1] );
	}

	private static int GetTraceback( LuaCall call )
	{
		var thread = call[1].Reference as LuaThread;
		var index = thread is null ? 1 : 2;
		var message = call[index];

		if ( !message.IsNil && !message.IsNumber && message.String is null )
			return call.Return( message );

		var trace = "stack traceback:\n" + (thread ?? call.Thread).GetTraceback();
		return call.Return( message.IsNil ? trace : $"{message}\n{trace}" );
	}
}
