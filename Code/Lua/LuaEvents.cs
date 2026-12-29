using System;

// what a metatable can answer for
public enum LuaEvent
{
	Index,
	NewIndex,
	Call,
	Eq,
	Lt,
	Le,
	Add,
	Sub,
	Mul,
	Div,
	Mod,
	Pow,
	Unm,
	Len,
	Concat,
	ToString,
	MetaTable,
	Mode
}

// the keys metatables use for events
public static class LuaEvents
{
	private static readonly LuaString[] NAMES = Enum.GetNames<LuaEvent>().Select( name => LuaString.Share( new LuaString( "__" + name.ToLowerInvariant() ) ) ).ToArray();

	// returns the key of an event
	public static LuaString GetName( LuaEvent name )
	{
		return NAMES[(int)name];
	}
}
