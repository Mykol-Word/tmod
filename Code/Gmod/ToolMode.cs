using System.Text.RegularExpressions;

// one of the tool gun's tools, with the settings the server reads from the player
public sealed class ToolMode
{
	private const string FOLDER = "gmod_tool/stools";

	public string Name { get; init; }
	public string Category { get; init; }
	public Dictionary<string, string> Settings { get; init; }

	// returns every tool in the lua the server has sent, by category and name
	public static List<ToolMode> FindAll( LuaFiles lua )
	{
		var tools = new List<ToolMode>();

		foreach ( var (path, contents) in lua.Files )
		{
			var name = LuaText.GetClassName( path, FOLDER );

			if ( name.Length == 0 )
				continue;

			var source = LuaText.Decode( contents );

			// tools hide themselves from the menu this way
			if ( LuaText.GetField( source, "TOOL", "AddToMenu", "true" ) == "false" )
				continue;

			tools.Add( new ToolMode
			{
				Name = name,
				Category = LuaText.GetField( source, "TOOL", "Category", "Other" ),
				Settings = ReadSettings( name, source )
			} );
		}

		return tools.OrderBy( tool => tool.Category ).ThenBy( tool => tool.Name ).ToList();
	}

	// returns the starting value of each of a tool's settings, by the name the server asks for
	private static Dictionary<string, string> ReadSettings( string tool, string source )
	{
		var settings = new Dictionary<string, string>();

		foreach ( Match match in Regex.Matches( source, @"^\s*TOOL\.ClientConVar(?:\[\s*""(\w+)""\s*\]|\.(\w+))\s*=\s*(?:""([^""]*)""|([-\w.]+))", RegexOptions.Multiline ) )
		{
			settings[$"{tool}_{match.Groups[1].Value}{match.Groups[2].Value}"] = match.Groups[3].Value + match.Groups[4].Value;
		}

		return settings;
	}
}
