// what the interpreter can do; A, B and D are registers unless said otherwise, and a constant is always one by its index
public enum LuaOp : ushort
{
	// A = B
	Move,
	// A = constant C
	LoadConstant,
	// A and the B registers after it = nil
	LoadNil,
	// A = the captured value B
	GetCapture,
	// what the captured variable B holds = A
	SetCapture,
	// A = a new captured variable holding A
	NewCell,
	// A = what captured variable B holds, and what captured variable A holds = B
	GetCell,
	SetCell,
	// A = the global named by constant C, and back, where D remembers its place in the table
	GetGlobal,
	SetGlobal,
	// A = B[D], A = B[constant C], where D remembers the constant's place in the table
	GetIndex,
	GetField,
	// A[D] = B, A[constant C] = B, where D remembers the constant's place in the table
	SetIndex,
	SetField,
	// A + 1 = B, A = B[constant C]
	GetMethod,
	// A = a table with room for B list and C other values
	NewTable,
	// the values from B on, D less one of them, go in table A's list from C on
	SetList,
	// A = B op D
	Add,
	Subtract,
	Multiply,
	Divide,
	Modulo,
	Power,
	// A = B op constant C
	AddConstant,
	SubtractConstant,
	MultiplyConstant,
	DivideConstant,
	ModuloConstant,
	PowerConstant,
	// A = op B
	Not,
	Negate,
	Length,
	// A = the C values from B on, joined
	Concat,
	// continue at C, where a loop also counts against the time limit
	Jump,
	Loop,
	// continue at C if A is true or not
	JumpIf,
	JumpIfNot,
	// continue at C if A compares to B
	JumpEqual,
	JumpNotEqual,
	JumpLess,
	JumpNotLess,
	JumpLessEqual,
	JumpNotLessEqual,
	// continue at C if A compares to constant B
	JumpEqualConstant,
	JumpNotEqualConstant,
	JumpLessConstant,
	JumpNotLessConstant,
	JumpLessEqualConstant,
	JumpNotLessEqualConstant,
	JumpMoreConstant,
	JumpNotMoreConstant,
	JumpMoreEqualConstant,
	JumpNotMoreEqualConstant,
	// A = a function made from inner source C
	Closure,
	// A and on = D less one of the extra arguments, or all of them if D is zero
	Vararg,
	// A and on = D less one results of calling A with B less one arguments, or all of either if zero
	Call,
	// returns what calling A with B less one arguments does
	TailCall,
	// returns B less one values from A on, or all of them if zero
	Return,
	// A, A + 1 and A + 2 hold a count, its end and its step; A + 3 = the count, or continue at C if there is none
	CountStart,
	CountNext,
	// A + 3 and on = D results of calling A with A + 1 and A + 2
	EachCall,
	// continue at C with A + 2 = A + 3, unless that is nil
	EachNext,
	// A = what the captured variable B holds
	GetSharedCapture
}

// one step of a compiled function
public struct LuaInstruction
{
	public LuaOp Op;
	public ushort A;
	public ushort B;
	public ushort D;
	public int C;
}

// a compiled function, which is shared by every function value made from it
public sealed class LuaPrototype
{
	public string Name { get; init; }
	public string File { get; init; }
	public int Line { get; init; }
	public int LastLine { get; init; }

	// whether this is a whole file and not a function in one
	public bool IsFile => Line == 0;

	public int ParameterCount { get; init; }
	public bool IsVararg { get; init; }
	public int RegisterCount { get; init; }
	public LuaInstruction[] Code { get; init; }
	public int[] Lines { get; init; }
	public LuaValue[] Constants { get; init; }

	// the constants that are texts, so that names need not be read to know they are
	public LuaString[] Texts { get; init; }
	public LuaPrototype[] Inner { get; init; }

	// where each captured variable is when a function is made: a register of the outer function, or one of its captures
	public (bool IsRegister, int Index)[] Captures { get; init; }
	public string[] CaptureNames { get; init; }

	// what the source calls the values an instruction uses, by the instruction and which value it is
	public Dictionary<(int Position, int Operand), (string Kind, string Name)> Names { get; init; }
	public string[] ParameterNames { get; init; }
}

// a variable that inner functions share
public sealed class LuaCell
{
	public LuaValue Value;
}
