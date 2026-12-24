// an engine object lua can hold, with the metatable that says what can be done with it
public class LuaUserdata
{
	public LuaTable Meta { get; set; }

	// what gmod's type function calls it
	public virtual string Kind => "UserData";

	// the table setfenv and getfenv use, which nothing else looks at
	public LuaTable Environment { get; set; }
}
