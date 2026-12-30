using System;

// a lua string, where every char is one byte, which remembers its hash since most of them are table keys
public sealed class LuaString : IEquatable<LuaString>
{
	private const int KEPT = 4096;

	// strings the game's own code used lately, most of which are names it uses again and again
	private static readonly (string Text, LuaString Known)[] recent = new (string, LuaString)[KEPT];
	private static readonly LuaString EMPTY = new( "" );

	// strings in scripts are the same object wherever they are, so that most keys are found without reading them
	private static readonly Dictionary<string, LuaString> shared = new();

	private int hash;

	public string Text { get; }

	public LuaString( string text )
	{
		Text = text;
	}

	// returns a string for lua, which is an old one if the same was wanted lately
	public static LuaString For( string text )
	{
		if ( text.Length == 0 )
			return EMPTY;

		// a few of the letters tell names apart well enough, and the whole hash is only worked out for new ones
		ref var known = ref recent[(text.Length * 31 + text[0] * 7 + text[text.Length / 2] * 131 + text[^1] * 1031) & (KEPT - 1)];

		if ( known.Text != text )
			known = (text, shared.GetValueOrDefault( text ) ?? new LuaString( text ));

		return known.Known;
	}

	// returns the string that stands for all in scripts with the same text
	public static LuaString Share( LuaString text )
	{
		return shared.TryGetValue( text.Text, out var known ) ? known : shared[text.Text] = text;
	}

	public bool Equals( LuaString other )
	{
		return ReferenceEquals( this, other ) || (other is not null && GetHashCode() == other.GetHashCode() && Text == other.Text);
	}

	public override bool Equals( object other )
	{
		return Equals( other as LuaString );
	}

	public override int GetHashCode()
	{
		if ( hash == 0 )
			hash = Text.GetHashCode() | 1;

		return hash;
	}

	public override string ToString()
	{
		return Text;
	}
}
