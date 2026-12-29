// a local variable, which lives outside the stack if an inner function uses it
public sealed class LuaLocal
{
	public string Name { get; init; }
	public bool IsCaptured { get; set; }

	// true if it changes after it got its first value
	public bool IsAssigned { get; set; }

	// true if inner functions have to share the variable itself, where otherwise its value is enough
	public bool IsShared => IsCaptured && IsAssigned;
	public int Register { get; set; }
}

// a variable of an outer function: one of the locals around it, or one it has from further out, with where that is a local
public sealed record LuaCapture( string Name, LuaLocal Local, int Outer, LuaLocal Source );

// a function's source, or a whole file's
public sealed class LuaFunctionSource
{
	public string Name { get; set; } = "";
	public int Line { get; init; }
	public int LastLine { get; set; }
	public bool IsVararg { get; set; }
	public List<LuaLocal> Parameters { get; } = new();
	public List<LuaCapture> Captures { get; } = new();
	public LuaBlock Block { get; set; }
}

public sealed record LuaBlock( List<LuaStatement> Statements );

public abstract record LuaExpression( int Line );

public sealed record LuaConstantExpression( int Line, LuaValue Value ) : LuaExpression( Line );

public sealed record LuaVarargExpression( int Line ) : LuaExpression( Line );

public sealed record LuaFunctionExpression( int Line, LuaFunctionSource Source ) : LuaExpression( Line );

public sealed record LuaLocalExpression( int Line, LuaLocal Local ) : LuaExpression( Line );

public sealed record LuaCaptureExpression( int Line, int Index, string Name, LuaLocal Source ) : LuaExpression( Line );

public sealed record LuaGlobalExpression( int Line, string Name ) : LuaExpression( Line );

public sealed record LuaIndexExpression( int Line, LuaExpression Table, LuaExpression Key ) : LuaExpression( Line );

// a call, of a method if it has a name
public sealed record LuaCallExpression( int Line, LuaExpression Target, string Method, List<LuaExpression> Arguments ) : LuaExpression( Line );

public sealed record LuaUnaryExpression( int Line, LuaOp Operator, LuaExpression Operand ) : LuaExpression( Line );

public sealed record LuaBinaryExpression( int Line, LuaOp Operator, LuaExpression Left, LuaExpression Right ) : LuaExpression( Line );

public sealed record LuaLogicalExpression( int Line, bool IsAnd, LuaExpression Left, LuaExpression Right ) : LuaExpression( Line );

// a comparison, where a swapped one asks if the right is less than the left
public sealed record LuaCompareExpression( int Line, LuaOp Operator, bool IsNegated, bool IsSwapped, LuaExpression Left, LuaExpression Right ) : LuaExpression( Line );

// several values joined by .., which happens in one go
public sealed record LuaConcatExpression( int Line, List<LuaExpression> Parts ) : LuaExpression( Line );

// a table, where entries without a key belong to its list
public sealed record LuaTableExpression( int Line, List<(LuaExpression Key, LuaExpression Value)> Entries ) : LuaExpression( Line );

// brackets, which cut a call or ... down to one value
public sealed record LuaBracketExpression( int Line, LuaExpression Inner ) : LuaExpression( Line );

public abstract record LuaStatement( int Line );

public sealed record LuaLocalStatement( int Line, List<LuaLocal> Locals, List<LuaExpression> Values ) : LuaStatement( Line );

public sealed record LuaLocalFunctionStatement( int Line, LuaLocal Local, LuaFunctionExpression Function ) : LuaStatement( Line );

public sealed record LuaAssignStatement( int Line, List<LuaExpression> Targets, List<LuaExpression> Values ) : LuaStatement( Line );

public sealed record LuaCallStatement( int Line, LuaExpression Call ) : LuaStatement( Line );

public sealed record LuaDoStatement( int Line, LuaBlock Block ) : LuaStatement( Line );

public sealed record LuaWhileStatement( int Line, LuaExpression Condition, LuaBlock Block ) : LuaStatement( Line );

public sealed record LuaRepeatStatement( int Line, LuaBlock Block, LuaExpression Condition ) : LuaStatement( Line );

public sealed record LuaIfStatement( int Line, List<(LuaExpression Condition, LuaBlock Block)> Branches, LuaBlock Otherwise ) : LuaStatement( Line );

public sealed record LuaCountStatement( int Line, LuaLocal Local, LuaExpression First, LuaExpression Last, LuaExpression Step, LuaBlock Block ) : LuaStatement( Line );

public sealed record LuaEachStatement( int Line, List<LuaLocal> Locals, List<LuaExpression> Values, LuaBlock Block ) : LuaStatement( Line );

public sealed record LuaReturnStatement( int Line, List<LuaExpression> Values ) : LuaStatement( Line );

public sealed record LuaBreakStatement( int Line ) : LuaStatement( Line );

public sealed record LuaContinueStatement( int Line ) : LuaStatement( Line );

public sealed record LuaGotoStatement( int Line, string Label ) : LuaStatement( Line );

public sealed record LuaLabelStatement( int Line, string Label ) : LuaStatement( Line );
