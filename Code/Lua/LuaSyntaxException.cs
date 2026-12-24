using System;

public sealed class LuaSyntaxException : Exception
{
	public LuaSyntaxException( string message, int line ) : base( $"line {line}: {message}" )
	{
	}
}
