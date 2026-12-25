using System;

// a lua string, where every char is one byte, which remembers its hash since most of them are table keys
public sealed class LuaString : IEquatable<LuaString>
{
	private const int KEPT = 4096;

	// strings the game's own code used lately, most of which are names it uses again and again
	private static readonly LuaString[] recent = new LuaString[KEPT];

	private int hash;

	public string Text { get; }

	public LuaString( string text )
	{
		Text = text;
	}

	// returns a string for lua, which is an old one if the same was wanted lately
	public static LuaString For( string text )
	{
		var hash = text.GetHashCode();
		var known = recent[hash & (KEPT - 1)];

		if ( known is not null && known.Text == text )
			return known;

		return recent[hash & (KEPT - 1)] = new LuaString( text ) { hash = hash | 1 };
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
