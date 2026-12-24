using System;

// a lua string, where every char is one byte, which remembers its hash since most of them are table keys
public sealed class LuaString : IEquatable<LuaString>
{
	private int hash;

	public string Text { get; }

	public LuaString( string text )
	{
		Text = text;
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
