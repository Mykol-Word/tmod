// sorts weapons into the numbered slots they are picked from
public static class WeaponSlots
{
	public const int COUNT = 6;

	private static readonly Dictionary<string, int> STOCK = new()
	{
		["weapon_crowbar"] = 0,
		["weapon_stunstick"] = 0,
		["weapon_physcannon"] = 0,
		["weapon_physgun"] = 0,
		["weapon_pistol"] = 1,
		["weapon_357"] = 1,
		["weapon_smg1"] = 2,
		["weapon_ar2"] = 2,
		["weapon_shotgun"] = 3,
		["weapon_crossbow"] = 3,
		["weapon_frag"] = 4,
		["weapon_rpg"] = 4,
		["weapon_slam"] = 4,
		["weapon_bugbait"] = 5
	};

	// returns the slot a weapon class belongs in, counting from zero
	public static int Find( string class_name, LuaFiles lua )
	{
		if ( STOCK.TryGetValue( class_name, out var slot ) )
			return slot;

		foreach ( var (path, contents) in lua.Files )
		{
			if ( LuaText.GetClassName( path, "weapons" ) == class_name && int.TryParse( LuaText.GetField( LuaText.Decode( contents ), "SWEP", "Slot", "" ), out slot ) )
				return int.Clamp( slot, 0, COUNT - 1 );
		}

		return 0;
	}
}
