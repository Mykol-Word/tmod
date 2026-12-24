using System;
/// <summary>
/// Resolves phrase references at the point of display, including data received from the host.
/// Plain text such as workshop titles and player names is kept as supplied.
/// </summary>
internal static class LocalizedText
{
	/// <summary>
	/// Resolves a hash-prefixed phrase and its named parameters using the local player's language.
	/// Parameter values can themselves be hash-prefixed phrase references.
	/// </summary>
	public static string Resolve( string text, Dictionary<string, string> tokens = null )
	{
		if ( string.IsNullOrEmpty( text ) || !text.StartsWith( '#' ) )
		{
			return text;
		}

		if ( text.StartsWith( "##", StringComparison.Ordinal ) )
		{
			return text[1..];
		}

		Dictionary<string, object> data = null;

		if ( tokens is not null )
		{
			data = new();

			foreach ( var token in tokens )
			{
				data[token.Key] = Resolve( token.Value );
			}
		}

		return Game.Language.GetPhrase( text[1..], data );
	}

	/// <summary>
	/// Escapes user-supplied parameter text so a leading hash cannot become a phrase reference.
	/// </summary>
	public static string Literal( string text )
	{
		return text?.StartsWith( '#' ) == true ? $"#{text}" : text;
	}
}
