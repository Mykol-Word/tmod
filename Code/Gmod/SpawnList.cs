// everything but props that the spawn menu offers, until gmod's own menu can run
public static class SpawnList
{
	private const string STOCK = "Half-Life 2";
	private const string OTHER = "Other";

	private static readonly string[] WEAPONS =
	{
		"weapon_crowbar", "weapon_stunstick", "weapon_physcannon", "weapon_physgun", "weapon_pistol", "weapon_357", "weapon_smg1",
		"weapon_ar2", "weapon_shotgun", "weapon_crossbow", "weapon_frag", "weapon_rpg", "weapon_slam", "weapon_bugbait"
	};

	private static readonly string[] ENTITIES =
	{
		"item_healthkit", "item_healthvial", "item_battery", "item_suit", "item_ammo_pistol", "item_ammo_pistol_large", "item_ammo_357",
		"item_ammo_smg1", "item_ammo_smg1_large", "item_ammo_smg1_grenade", "item_ammo_ar2", "item_ammo_ar2_altfire", "item_box_buckshot",
		"item_ammo_crossbow", "item_rpg_round", "combine_mine", "grenade_helicopter"
	};

	private static readonly string[] NPCS =
	{
		"npc_alyx", "npc_barney", "npc_breen", "npc_citizen", "npc_dog", "npc_eli", "npc_gman", "npc_kleiner", "npc_monk", "npc_mossman",
		"npc_vortigaunt", "npc_combine_s", "npc_metropolice", "npc_manhack", "npc_cscanner", "npc_rollermine", "npc_turret_floor",
		"npc_zombie", "npc_fastzombie", "npc_poisonzombie", "npc_headcrab", "npc_headcrab_fast", "npc_antlion", "npc_antlionguard",
		"npc_crow", "npc_pigeon", "npc_seagull"
	};

	private static readonly string[] VEHICLES =
	{
		"Jeep", "Airboat", "Pod", "Chair_Wood", "Chair_Plastic", "Chair_Office1", "Chair_Office2", "Seat_Jeep", "Seat_Airboat"
	};

	// returns the stock weapons and those the server's addons bring
	public static List<SpawnItem> GetWeapons( LuaFiles lua )
	{
		return MakeItems( WEAPONS, "gm_giveswep" ).Concat( FindScripted( lua, "weapons", "SWEP", "gm_giveswep" ) ).ToList();
	}

	// returns the stock entities and those the server's addons bring
	public static List<SpawnItem> GetEntities( LuaFiles lua )
	{
		return MakeItems( ENTITIES, "gm_spawnsent" ).Concat( FindScripted( lua, "entities", "ENT", "gm_spawnsent" ) ).ToList();
	}

	// returns the stock npcs
	public static List<SpawnItem> GetNpcs()
	{
		return MakeItems( NPCS, "gmod_spawnnpc" ).ToList();
	}

	// returns the stock vehicles and seats
	public static List<SpawnItem> GetVehicles()
	{
		return MakeItems( VEHICLES, "gm_spawnvehicle" ).ToList();
	}

	// returns an item for each class name
	private static IEnumerable<SpawnItem> MakeItems( IEnumerable<string> classes, string command )
	{
		return classes.Select( name => new SpawnItem( name, $"{command} {name}", STOCK ) );
	}

	// returns the classes written in lua that players may spawn
	private static IEnumerable<SpawnItem> FindScripted( LuaFiles lua, string folder, string table, string command )
	{
		return lua.Files
			.Where( file => LuaText.GetClassName( file.Key, folder ).Length > 0 )
			.Select( file => (Class: LuaText.GetClassName( file.Key, folder ), Source: LuaText.Decode( file.Value )) )
			.Where( file => LuaText.GetField( file.Source, table, "Spawnable", "" ) == "true" )
			.DistinctBy( file => file.Class )
			.Select( file => new SpawnItem( GetTitle( file.Source, table, file.Class ), $"{command} {file.Class}", LuaText.GetField( file.Source, table, "Category", OTHER ) ) );
	}

	// returns the name a class is shown by, which is its own if the real one has to be translated
	private static string GetTitle( string source, string table, string class_name )
	{
		var title = LuaText.GetField( source, table, "PrintName", class_name );
		return title.Length == 0 || title.StartsWith( '#' ) || title.Contains( '(' ) ? class_name : title;
	}
}
