// picks shipped weapons to show in place of gmod's
public static class StandIn
{
	private static readonly (string Word, WeaponStandIn Weapon)[] WEAPON_MODELS =
	{
		("physgun", new( "physgun", "physgun", "physgun", "physgun", "physgun", Crosshairs.Pistol )),
		("physcannon", new( "physgun", "physgun", "physgun", "physgun", "physgun", Crosshairs.Pistol )),
		("tool", new( "toolgun", "toolgun", "toolgun", "toolgun", "pistol", Crosshairs.Pistol )),
		("crowbar", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons", Crosshairs.Grenade )),
		("stunstick", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons", Crosshairs.Grenade )),
		("pistol", new( "usp", "usp", "usp", "up_45", "pistol", Crosshairs.Pistol )),
		("357", new( "magnum", "magnum", "revolver", "ironwood__357", "pistol", Crosshairs.Pistol )),
		("smg", new( "mp5", "mp5", "mp5", "sg_5", "rifle", Crosshairs.Rifle )),
		("ar2", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle", Crosshairs.Rifle )),
		("rifle", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle", Crosshairs.Rifle )),
		("shotgun", new( "shotgun", "spaghellim4", "shotgun", "spaghelli_m4", "shotgun", Crosshairs.Shotgun )),
		("crossbow", new( "m700", "m700", "sniper", "m700", "rifle", Crosshairs.Pistol )),
		("sniper", new( "m700", "m700", "sniper", "m700", "rifle", Crosshairs.Pistol )),
		("frag", new( "grenade", "he_grenade", "grenade", "grenade", "holditem", Crosshairs.Grenade )),
		("grenade", new( "grenade", "he_grenade", "grenade", "grenade", "holditem", Crosshairs.Grenade )),
		("knife", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons", Crosshairs.Grenade )),
		("melee", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons", Crosshairs.Grenade )),
		("pist_", new( "usp", "usp", "usp", "up_45", "pistol", Crosshairs.Pistol )),
		("rif_", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle", Crosshairs.Rifle )),
		("shot_", new( "shotgun", "spaghellim4", "shotgun", "spaghelli_m4", "shotgun", Crosshairs.Shotgun )),
		("snip_", new( "m700", "m700", "sniper", "m700", "rifle", Crosshairs.Pistol )),
		("mach_", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle", Crosshairs.Rifle )),
		("rpg", new( "rpg", "recoillessrifle", "rpg", "ashford_r_7", "rpg", Crosshairs.Rpg ))
	};

	// returns what to show for a weapon by its class, or else by its model, or null if nothing resembles it
	public static WeaponStandIn ForWeapon( string class_name, string model )
	{
		return ForWeapon( class_name ) ?? ForWeapon( model[(model.LastIndexOf( '/' ) + 1)..] );
	}

	// returns what to show for a weapon class, or null if nothing resembles it
	public static WeaponStandIn ForWeapon( string class_name )
	{
		return WEAPON_MODELS.FirstOrDefault( weapon => class_name.Contains( weapon.Word, System.StringComparison.OrdinalIgnoreCase ) ).Weapon;
	}
}
