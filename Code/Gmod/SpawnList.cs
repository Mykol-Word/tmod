using System;

// what the spawn menu offers besides props, as gmod's and the addons' scripts list it
public sealed class SpawnList
{
	private const string OTHER = "#spawnmenu.category.other";
	private const string MODELS = "stand_ins/entities.txt";

	public static readonly SpawnList ENTITIES = new( "SpawnableEntities", "gm_spawnsent", 0 );
	public static readonly SpawnList VEHICLES = new( "Vehicles", "gm_spawnvehicle", 1 );
	public static readonly SpawnList NPCS = new( "NPC", "gmod_spawnnpc", 2 );
	public static readonly SpawnList WEAPONS = new( "Weapon", "gm_giveswep", 3 );

	// models of stock things whose lists have none
	private static readonly Lazy<Dictionary<string, string>> models = new( () => FileSystem.Mounted.ReadAllText( MODELS ).Split( '\n', StringSplitOptions.TrimEntries ).Where( line => line != "" && !line.StartsWith( '#' ) ).Select( line => line.Split( ' ' ) ).ToDictionary( part => part[0], part => part[1] ) );

	private readonly string list;
	private readonly string command;

	// what the tool gun's creator calls this kind of thing
	public int Creator { get; }

	private SpawnList( string list, string command, int creator )
	{
		this.list = list;
		this.command = command;
		Creator = creator;
	}

	// returns everything that scripts put on the list, by name
	public List<SpawnItem> Read( ClientLua lua )
	{
		var items = new List<SpawnItem>();
		var entries = lua.CallLibrary( "list", "Get", list ).Table;
		var key = LuaValue.Nil;

		while ( entries is not null && entries.Next( ref key, out var entry ) )
		{
			if ( entry.Table is { } about && key.String is { } name && (this != WEAPONS || about["Spawnable"].IsTrue) )
				items.Add( MakeItem( lua, name.Text, about ) );
		}

		return items.OrderBy( item => item.Name ).ToList();
	}

	// returns the weapons that scripts let npcs carry, as their titles and classes
	public static List<(string Title, string Class)> ReadNpcWeapons( ClientLua lua )
	{
		var weapons = new List<(string, string)>();
		var entries = lua.CallLibrary( "list", "Get", "NPCUsableWeapons" ).Table;
		var key = LuaValue.Nil;

		while ( entries is not null && entries.Next( ref key, out var entry ) )
		{
			if ( entry.Table?["class"].String?.Text is { } name )
				weapons.Add( (Read( lua, entry.Table, "title", $"#{name}" ), name) );
		}

		return weapons.OrderBy( weapon => weapon.Item1 ).ToList();
	}

	// returns the model that shows what something to spawn is, by its class and whichever list it is on, or nothing if that is not known
	public static string FindModel( ClientLua lua, string class_name )
	{
		foreach ( var kind in new[] { ENTITIES, VEHICLES, NPCS, WEAPONS } )
		{
			var key = LuaValue.Nil;
			var entries = lua.CallLibrary( "list", "Get", kind.list ).Table;

			while ( entries is not null && entries.Next( ref key, out var entry ) )
			{
				if ( entry.Table is { } about && key.String is { } name && name.Text.Equals( class_name, StringComparison.OrdinalIgnoreCase ) )
					return kind.FindModel( lua, name.Text, about );
			}
		}

		return "";
	}

	// returns true if a class is on the list
	public bool Has( ClientLua lua, string class_name )
	{
		return lua.CallLibrary( "list", "Get", list ).Table?[class_name].Table is not null;
	}

	private string FindModel( ClientLua lua, string name, LuaTable about )
	{
		return GetText( about, "Model" ) ?? GetText( GetScript( lua, name ), this == WEAPONS ? "WorldModel" : "Model" ) ?? models.Value.GetValueOrDefault( name.ToLowerInvariant(), "" );
	}

	private LuaTable GetScript( ClientLua lua, string name )
	{
		return this == WEAPONS ? lua.CallLibrary( "weapons", "GetStored", name ).Table : lua.CallLibrary( "scripted_ents", "GetStored", name ).Table?["t"].Table;
	}

	private SpawnItem MakeItem( ClientLua lua, string name, LuaTable about )
	{
		var script = GetScript( lua, name );
		var author = GetText( about, "Author" ) ?? GetText( script, "Author" );
		var notes = new[] { "Information", "Purpose", "Instructions" }.Select( field => GetText( about, field ) ?? GetText( script, field ) ).Append( author is null ? null : $"{lua.ReadText( "#entityinfo.author" )} {author}" );

		return new SpawnItem( Read( lua, about, this == WEAPONS || this == ENTITIES ? "PrintName" : "Name", name ), $"{command} {name}", Read( lua, about, "Category", OTHER ) )
		{
			Class = name,
			Creator = Creator,
			Image = GetText( about, "IconOverride" ) ?? $"entities/{name}.png",
			Model = FindModel( lua, name, about ),
			Notes = string.Join( "\n", notes.Where( note => note is not null ).Select( lua.ReadText ) ),
			IsAdminOnly = about["AdminOnly"].IsTrue,
			Weapons = ReadWeapons( about["Weapons"].Table )
		};
	}

	private static List<string> ReadWeapons( LuaTable list )
	{
		var weapons = new List<string>();
		var key = LuaValue.Nil;

		while ( list is not null && list.Next( ref key, out var weapon ) )
		{
			if ( weapon.String is { Text.Length: > 0 } name )
				weapons.Add( name.Text );
		}

		return weapons;
	}

	// returns a field as it should be shown, or something else without it
	private static string Read( ClientLua lua, LuaTable table, string field, string fallback )
	{
		return lua.ReadText( GetText( table, field ) ?? fallback );
	}

	private static string GetText( LuaTable table, string field )
	{
		return table?[field].String?.Text is { Length: > 0 } text ? text : null;
	}
}
