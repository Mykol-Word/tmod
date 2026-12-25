using System;
using System.Text;

// gmod's functions that keep what players make in files: duplications and saves
public static class CreationApi
{
	public const string DUPES = "dupes/";
	public const string SAVES = "saves/";
	public const string DUPE_END = ".dupe";

	private const string DUPE_START = "DUPE";
	private const string SAVE_START = "GMS3";
	private const string DATE = "yyyy-MM-dd HH-mm-ss";

	// how packed data begins, and how far into a file that can be
	private static readonly byte[] PACKED_START = [0x5D, 0, 0];
	private const int MAX_HEADER = 64;

	public static void Add( ClientLua lua )
	{
		lua.Api.Add( "engine.WriteDupe", call =>
		{
			var path = $"{DUPES}{DateTime.Now.ToString( DATE )}";
			Write( lua, path + DUPE_END, DUPE_START + call.String( 1 ) );
			Write( lua, path + ".jpg", call.String( 2 ) );
			return call.Return( path + DUPE_END );
		} );
		lua.Api.Add( "engine.OpenDupe", call => call.Return( Open( lua, call.String( 1 ) ) ) );
		lua.Api.Add( "engine.WriteSave", call =>
		{
			var name = string.Concat( call.String( 2 ).ToLowerInvariant().Where( letter => char.IsAsciiLetterOrDigit( letter ) || letter is ' ' or '-' or '_' ) );
			Write( lua, $"{SAVES}{name}.gms", $"{SAVE_START}{lua.Client.Map}\0{call.String( 1 )}" );
			return call.Return();
		} );
	}

	// returns the paths of the player's duplications, the newest first
	public static List<string> GetDupes( ClientLua lua )
	{
		return lua.Data.GetFiles( DUPES.TrimEnd( '/' ) ).Where( name => name.EndsWith( DUPE_END ) ).OrderDescending().Select( name => DUPES + name ).ToList();
	}

	// removes a duplication and its picture
	public static void DeleteDupe( ClientLua lua, string path )
	{
		lua.Data.Delete( path );
		lua.Data.Delete( path.Replace( DUPE_END, ".jpg" ) );
	}

	private static void Write( ClientLua lua, string path, string contents )
	{
		lua.Data.MakeFolder( path[..path.IndexOf( '/' )] );
		lua.Data.Write( path, Encoding.Latin1.GetBytes( contents ) );
	}

	// returns a table with the packed part of a duplication, or nil if the file is not one
	private static LuaValue Open( ClientLua lua, string name )
	{
		if ( !name.EndsWith( DUPE_END ) || FileApi.Read( lua, name, "GAME" ) is not { } contents )
			return LuaValue.Nil;

		var start = contents.AsSpan( 0, Math.Min( contents.Length, MAX_HEADER ) ).IndexOf( PACKED_START );
		return start < 0 ? LuaValue.Nil : new LuaTable { ["data"] = Encoding.Latin1.GetString( contents, start, contents.Length - start ) };
	}
}
