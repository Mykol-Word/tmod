using System;

public sealed class LuaSyntaxException : Exception
{
	public string Reason { get; }
	public int Line { get; }

	public LuaSyntaxException( string message, int line ) : base( $"line {line}: {message}" )
	{
		Reason = message;
		Line = line;
	}
}
