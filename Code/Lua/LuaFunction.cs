// anything lua can call
public abstract class LuaFunction
{
	// where the function looks for its globals
	public LuaTable Environment { get; set; }
}

// a function written in lua, with the outer variables it uses
public sealed class LuaClosure : LuaFunction
{
	public LuaPrototype Prototype { get; }

	// the values of outer variables, or the cells of those that change
	public LuaValue[] Captures { get; }

	// what a call needs of the prototype, kept here since that is seldom in the processor's cache
	public LuaInstruction[] Code { get; }
	public LuaValue[] Constants { get; }
	public LuaString[] Texts { get; }
	public int ParameterCount { get; }
	public int RegisterCount { get; }
	public bool IsVararg { get; }

	public LuaClosure( LuaPrototype prototype, LuaValue[] captures, LuaTable environment )
	{
		Prototype = prototype;
		Captures = captures;
		Environment = environment;
		Code = prototype.Code;
		Constants = prototype.Constants;
		Texts = prototype.Texts;
		ParameterCount = prototype.ParameterCount;
		RegisterCount = prototype.RegisterCount;
		IsVararg = prototype.IsVararg;
	}
}

// does the work of a native function, returning how many values it gave
public delegate int LuaCallback( LuaCall call );

// tells what a key of a value gives, for metatables
public delegate LuaValue LuaGetter( LuaThread thread, in LuaValue target, in LuaValue key );

public enum LuaNativeKind
{
	Plain,

	// these change what the interpreter does next, so it handles them itself
	ProtectedCall,
	HandledCall,
	Yield
}

// a function written in c#
public sealed class LuaNative : LuaFunction
{
	public string Name { get; }
	public LuaCallback Callback { get; }
	public LuaNativeKind Kind { get; init; }

	// what the function does if it only looks up a key, which needs no call then, or null
	public LuaGetter Getter { get; init; }

	public LuaNative( string name, LuaCallback callback )
	{
		Name = name;
		Callback = callback;
	}
}
