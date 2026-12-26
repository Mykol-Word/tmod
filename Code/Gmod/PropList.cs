using System;

// a named list of props in the spawn menu
public sealed class PropList
{
	// what the tool gun's creator calls props
	public const int CREATOR = 4;
	private const string FILE = "spawnlists/props.json";
	private const string MODELS = "models/";
	private const string MODEL = ".mdl";

	public sealed record Group( string Title, List<string> Models );

	public string Title { get; set; }

	// the title of the list this one is under, or null
	public string Parent { get; set; }
	public string Icon { get; set; }
	public List<Group> Groups { get; set; }

	// returns every list that ships with the game
	public static List<PropList> LoadAll()
	{
		return FileSystem.Mounted.ReadJson<List<PropList>>( FILE );
	}

	// returns the lists that scripts add to the menu
	public static List<PropList> ReadScripted( ClientLua lua )
	{
		lua.CallLibrary( "hook", "Run", "PopulatePropMenu" );
		var lists = new List<PropList>();
		var entries = lua.CallLibrary( "spawnmenu", "GetPropTable" ).Table;
		var key = LuaValue.Nil;

		while ( entries is not null && entries.Next( ref key, out var entry ) )
		{
			if ( entry.Table is { } about && about["contents"].Table is { } contents )
				lists.Add( new PropList { Title = lua.ReadText( about["name"].String?.Text ?? "" ), Groups = ReadGroups( lua, contents ) } );
		}

		return lists;
	}

	// returns a list of the models of each addon that brings any
	public static List<PropList> ReadAddons( ContentFiles files )
	{
		return files.Sources.OfType<GmaArchive>().Select( addon => new PropList
		{
			Title = addon.Name,
			Groups = [new Group( "", addon.Files.Where( file => file.StartsWith( MODELS, StringComparison.OrdinalIgnoreCase ) && file.EndsWith( MODEL, StringComparison.OrdinalIgnoreCase ) ).Order().ToList() )]
		} ).Where( list => list.Groups[0].Models.Count > 0 ).OrderBy( list => list.Title ).ToList();
	}

	// returns the models of a script's list, under the headers between them
	private static List<Group> ReadGroups( ClientLua lua, LuaTable contents )
	{
		var groups = new List<Group> { new( "", new() ) };

		for ( var i = 1; contents[i].Table is { } item; i++ )
		{
			if ( item["type"].String?.Text == "header" )
				groups.Add( new Group( lua.ReadText( item["text"].String?.Text ?? "" ), new() ) );
			else if ( item["model"].String?.Text is { } model )
				groups[^1].Models.Add( model );
		}

		return groups.Where( group => group.Models.Count > 0 ).ToList();
	}
}
