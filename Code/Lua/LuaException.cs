using System;

// an error raised by or in lua, which pcall can catch
public sealed class LuaException : Exception
{
	// what was given to error, usually a string
	public LuaValue Value { get; }

	// where it happened, one function per line
	public string Traceback { get; set; } = "";

	// true once the message starts with the file and line
	public bool IsPlaced { get; init; }

	public LuaException( string message ) : base( message )
	{
		Value = message;
	}

	public LuaException( LuaValue value ) : base( value.ToString() )
	{
		Value = value;
		IsPlaced = true;
	}
}

// raised when lua runs for too long, which pcall cannot catch
public sealed class LuaTimeoutException : Exception
{
	public LuaTimeoutException() : base( "lua ran for too long and was stopped" )
	{
	}
}
