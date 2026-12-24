// what the spawn menu offers, until gmod's own menu can run
public static class SpawnList
{
	private static readonly string[] PROPS =
	{
		"props_c17/oildrum001", "props_c17/oildrum001_explosive", "props_junk/wood_crate001a", "props_junk/wood_crate002a",
		"props_junk/wood_pallet001a", "props_junk/cardboard_box001a", "props_junk/plasticcrate01a", "props_junk/trashdumpster01a",
		"props_junk/trashdumpster02", "props_junk/trashdumpster02b", "props_junk/trafficcone001a", "props_junk/sawblade001a",
		"props_junk/propane_tank001a", "props_junk/gascan001a", "props_junk/watermelon01", "props_junk/metalbucket01a",
		"props_junk/harpoon002a", "props_junk/ibeam01a", "props_junk/pushcart01a", "props_junk/popcan01a",
		"props_c17/furniturechair001a", "props_c17/furnituretable001a", "props_c17/furnituretable002a", "props_c17/furniturecouch001a",
		"props_c17/furniturebathtub001a", "props_c17/furnituresink001a", "props_c17/furniturestove001a", "props_c17/furniturefridge001a",
		"props_c17/furnituredresser001a", "props_c17/lockers001a", "props_c17/fence01a", "props_c17/fence03a",
		"props_c17/concrete_barrier001a", "props_c17/door01_left", "props_c17/gravestone001a", "props_c17/doll01",
		"props_wasteland/controlroom_filecabinet002a", "props_wasteland/controlroom_desk001b", "props_wasteland/controlroom_chair001a", "props_wasteland/kitchen_counter001a",
		"props_wasteland/laundry_dryer002", "props_wasteland/cargo_container01", "props_interiors/bathtub01a", "props_interiors/vendingmachinesoda01a",
		"props_vehicles/car001a_hatchback", "props_vehicles/tire001a_tractor", "props_vehicles/carparts_wheel01a", "props_borealis/bluebarrel001",
		"props_phx/construct/metal_plate1", "props_phx/construct/metal_plate2x2", "props_phx/construct/metal_plate4x4", "props_phx/construct/wood/wood_panel2x2",
		"hunter/blocks/cube1x1x1", "hunter/blocks/cube2x2x2", "hunter/plates/plate2x2", "hunter/plates/plate4x4"
	};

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

	// returns every tab of the menu, adding the weapons and entities the server's addons bring
	public static List<(string Name, List<SpawnItem> Items)> Build( LuaFiles lua )
	{
		return new()
		{
			("props", PROPS.Select( path => new SpawnItem( path[(path.IndexOf( '/' ) + 1)..], $"gm_spawn models/{path}.mdl" ) ).ToList()),
			("weapons", MakeItems( WEAPONS, "gm_giveswep" ).Concat( FindScripted( lua, "weapons", "SWEP", "gm_giveswep" ) ).ToList()),
			("entities", MakeItems( ENTITIES, "gm_spawnsent" ).Concat( FindScripted( lua, "entities", "ENT", "gm_spawnsent" ) ).ToList()),
			("npcs", MakeItems( NPCS, "gmod_spawnnpc" ).ToList()),
			("vehicles", MakeItems( VEHICLES, "gm_spawnvehicle" ).ToList())
		};
	}

	// returns an item for each class name
	private static IEnumerable<SpawnItem> MakeItems( IEnumerable<string> classes, string command )
	{
		return classes.Select( name => new SpawnItem( name, $"{command} {name}" ) );
	}

	// returns the classes written in lua that players may spawn
	private static IEnumerable<SpawnItem> FindScripted( LuaFiles lua, string folder, string table, string command )
	{
		return lua.Files
			.Where( file => LuaText.GetClassName( file.Key, folder ).Length > 0 )
			.Select( file => (Class: LuaText.GetClassName( file.Key, folder ), Source: LuaText.Decode( file.Value )) )
			.Where( file => LuaText.GetField( file.Source, table, "Spawnable", "" ) == "true" )
			.DistinctBy( file => file.Class )
			.Select( file => new SpawnItem( GetTitle( file.Source, table, file.Class ), $"{command} {file.Class}" ) );
	}

	// returns the name a class is shown by, which is its own if the real one has to be translated
	private static string GetTitle( string source, string table, string class_name )
	{
		var title = LuaText.GetField( source, table, "PrintName", class_name );
		return title.Length == 0 || title.StartsWith( '#' ) || title.Contains( '(' ) ? class_name : title;
	}
}
