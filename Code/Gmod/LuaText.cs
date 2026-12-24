using System.Text;
using System.Text.RegularExpressions;

// finds simple values in lua source, until the lua can be run
public static class LuaText
{
	// returns the text of a lua file
	public static string Decode( byte[] contents )
	{
		return Encoding.UTF8.GetString( contents );
	}

	// returns the value assigned to a field such as SWEP.Slot, or the fallback if there is none
	public static string GetField( string source, string table, string field, string fallback )
	{
		var match = Regex.Match( source, $@"^\s*{table}\.{field}\s*=\s*(?:""([^""]*)""|([^\s;,]+))", RegexOptions.Multiline );

		if ( !match.Success )
			return fallback;

		return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
	}

	// returns the class name in a path such as lua/weapons/name/shared.lua, or nothing if it is not in that folder
	public static string GetClassName( string path, string folder )
	{
		var match = Regex.Match( path, $@"(?:^|/){folder}/([^/]+?)(?:\.lua$|/(?:shared|cl_init|init)\.lua$)" );
		return match.Success ? match.Groups[1].Value : "";
	}
}
