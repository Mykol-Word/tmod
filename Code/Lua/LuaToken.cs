public enum LuaTokenType
{
	Name,
	Keyword,
	Number,
	String,
	Symbol,
	End
}

// one piece of lua source, with gmod's c style operators already turned into lua's
public readonly record struct LuaToken( LuaTokenType Type, string Text, int Line );
