using System;

public sealed class LuaSyntaxException : Exception
{
	public string Reason { get; }
	public int Line { get; }

	// the script it is in, once that is known
	public string File { get; set; } = "?";

	public override string Message => $"{File}:{Line}: {Reason}";

	public LuaSyntaxException( string message, int line ) : base( message )
	{
		Reason = message;
		Line = line;
	}
}
