using System.Text;

// turns text into what lua sees and back, as lua only knows bytes
public static class LuaText
{
	// returns the text of a lua file
	public static string Decode( byte[] contents )
	{
		return Encoding.UTF8.GetString( contents );
	}

	// returns text as the bytes lua sees
	public static string ToBytes( string text )
	{
		return Encoding.Latin1.GetString( Encoding.UTF8.GetBytes( text ) );
	}

	// returns text from lua as the letters its bytes stand for
	public static string FromBytes( string text )
	{
		foreach ( var letter in text )
		{
			if ( !char.IsAscii( letter ) )
				return Encoding.UTF8.GetString( Encoding.Latin1.GetBytes( text ) );
		}

		return text;
	}
}
