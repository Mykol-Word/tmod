using System;
using System.IO;
using System.Text;

// valve's text format of names with values or blocks, used by materials, scripts and models
public sealed class KeyValues
{
	private const int MAX_DEPTH = 64;

	public string Name { get; init; } = "";

	// the text after the name, or null for a block
	public string Value { get; init; }
	public List<KeyValues> Children { get; } = new();

	// returns the top level entries of a file as the children of one block, where backslashes can stand for other letters
	public static KeyValues Parse( string text, bool has_escapes = false )
	{
		var root = new KeyValues();
		var at = 0;
		ReadBlock( text, ref at, root, 0, has_escapes );
		return root;
	}

	// returns the first entry with a name, or null
	public KeyValues Find( string name )
	{
		return Children.Find( child => child.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) );
	}

	// returns the value of the first entry with a name, or a fallback
	public string Get( string name, string fallback = "" )
	{
		return Find( name )?.Value ?? fallback;
	}

	// adds entries until the block or the file ends
	private static void ReadBlock( string text, ref int at, KeyValues block, int depth, bool has_escapes )
	{
		if ( depth > MAX_DEPTH )
			throw new InvalidDataException( "blocks are nested too deep" );

		while ( ReadToken( text, ref at, has_escapes, out var name, out var is_quoted ) )
		{
			if ( !is_quoted && name == "}" )
				return;

			// a condition like [$x360] after an entry, which is only true for what does not run on a console
			if ( !is_quoted && name.StartsWith( '[' ) )
			{
				if ( block.Children.Count > 0 && name.StartsWith( "[$X", StringComparison.OrdinalIgnoreCase ) )
					block.Children.RemoveAt( block.Children.Count - 1 );

				continue;
			}

			if ( !is_quoted && name == "{" )
				continue;

			if ( !ReadToken( text, ref at, has_escapes, out var value, out is_quoted ) )
				return;

			if ( !is_quoted && value.StartsWith( '[' ) && !ReadToken( text, ref at, has_escapes, out value, out is_quoted ) )
				return;

			if ( !is_quoted && value == "}" )
				return;

			if ( is_quoted || value != "{" )
			{
				block.Children.Add( new KeyValues { Name = name, Value = value } );
				continue;
			}

			var child = new KeyValues { Name = name };
			block.Children.Add( child );
			ReadBlock( text, ref at, child, depth + 1, has_escapes );
		}
	}

	// reads the next word, brace or quoted text, returning false at the end
	private static bool ReadToken( string text, ref int at, bool has_escapes, out string token, out bool is_quoted )
	{
		SkipSpace( text, ref at );
		token = "";
		is_quoted = false;

		if ( at >= text.Length )
			return false;

		if ( text[at] is '{' or '}' )
		{
			token = text[at++].ToString();
			return true;
		}

		is_quoted = text[at] == '"';

		if ( is_quoted )
			at++;

		var word = new StringBuilder();

		while ( at < text.Length && !IsEnd( text[at], is_quoted ) )
		{
			if ( is_quoted && has_escapes && text[at] == '\\' && at + 1 < text.Length )
			{
				at++;
				word.Append( text[at] switch
				{
					'n' => '\n',
					't' => '\t',
					var letter => letter
				} );
				at++;
				continue;
			}

			word.Append( text[at++] );
		}

		if ( is_quoted )
			at++;

		token = word.ToString();
		return true;
	}

	private static bool IsEnd( char letter, bool is_quoted )
	{
		return is_quoted ? letter == '"' : char.IsWhiteSpace( letter ) || letter is '{' or '}' or '"';
	}

	// moves past spaces and comments
	private static void SkipSpace( string text, ref int at )
	{
		while ( at < text.Length )
		{
			if ( char.IsWhiteSpace( text[at] ) || text[at] == '\0' )
			{
				at++;
			}
			else if ( text[at] == '/' && at + 1 < text.Length && text[at + 1] == '/' )
			{
				while ( at < text.Length && text[at] != '\n' )
				{
					at++;
				}
			}
			else
			{
				return;
			}
		}
	}
}
