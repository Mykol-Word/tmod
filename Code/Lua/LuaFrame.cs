// a function that is running, or a protected call around one
public sealed class LuaFrame
{
	public LuaClosure Closure { get; set; }

	// where the function was on the stack, which is where its results go
	public int Slot { get; set; }

	// where its registers begin
	public int First { get; set; }

	// the instruction after the one it is at
	public int Position;

	// how many results the caller wants
	public int Wanted { get; set; }
	public int ExtraFirst { get; set; }
	public int ExtraCount { get; set; }

	// where on the stack its first result goes instead, if it answers for a metatable, or none
	public int Target { get; set; }

	// true for a protected call, which has no code of its own
	public bool IsProtected { get; set; }
	public LuaValue Handler { get; set; }

	public LuaPrototype Prototype => Closure?.Prototype;

	// true if it is at a call written in its source
	public bool IsCalling => Prototype is { } prototype && Position > 0 && prototype.Code[Position - 1].Op is LuaOp.Call or LuaOp.TailCall;

	// returns what the source calls a value the current instruction uses, or null if it has no name
	public (string Kind, string Name)? FindName( int operand )
	{
		return Prototype is { } prototype && prototype.Names.TryGetValue( (Position - 1, operand), out var name ) ? name : null;
	}

	// the line it is at
	public int Line => Prototype is { } prototype && Position > 0 ? prototype.Lines[Position - 1] : -1;
}
