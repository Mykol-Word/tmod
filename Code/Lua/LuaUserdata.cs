// an engine object lua can hold, with the metatable that says what can be done with it
public class LuaUserdata
{
	public LuaTable Meta { get; set; }

	// what gmod's type function calls it
	public virtual string Kind => "UserData";

	// returns true and what a key holds if the object answers for it itself, before its metatable is asked
	public virtual bool TryGet( in LuaValue key, out LuaValue value )
	{
		value = default;
		return false;
	}

	// returns true if the object took a new value for a key, before its metatable is asked
	public virtual bool TrySet( in LuaValue key, in LuaValue value )
	{
		return false;
	}

	// the table setfenv and getfenv use, which nothing else looks at
	public LuaTable Environment { get; set; }
}
