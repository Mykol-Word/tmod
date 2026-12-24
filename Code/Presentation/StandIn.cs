// picks shipped weapons to show in place of gmod's
public static class StandIn
{
	private static readonly (string Word, WeaponStandIn Weapon)[] WEAPON_MODELS =
	{
		("physgun", new( "physgun", "physgun", "physgun", "physgun", "physgun", Crosshairs.Pistol )),
		("physcannon", new( "physgun", "physgun", "physgun", "physgun", "physgun", Crosshairs.Pistol, "weapons/physcannon/superphys_launch1.wav" )),
		("tool", new( "toolgun", "toolgun", "toolgun", "toolgun", "pistol", Crosshairs.Pistol )),
		("crowbar", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons", Crosshairs.Grenade, "weapons/iceaxe/iceaxe_swing1.wav" )),
		("stunstick", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons", Crosshairs.Grenade, "weapons/stunstick/stunstick_swing1.wav" )),
		("pistol", new( "usp", "usp", "usp", "up_45", "pistol", Crosshairs.Pistol, "weapons/pistol/pistol_fire2.wav" )),
		("357", new( "magnum", "magnum", "revolver", "ironwood__357", "pistol", Crosshairs.Pistol, "weapons/357/357_fire2.wav" )),
		("smg", new( "mp5", "mp5", "mp5", "sg_5", "rifle", Crosshairs.Rifle, "weapons/smg1/smg1_fire1.wav" )),
		("ar2", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle", Crosshairs.Rifle, "weapons/ar2/fire1.wav" )),
		("rifle", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle", Crosshairs.Rifle, "weapons/ar2/fire1.wav" )),
		("shotgun", new( "shotgun", "spaghellim4", "shotgun", "spaghelli_m4", "shotgun", Crosshairs.Shotgun, "weapons/shotgun/shotgun_fire7.wav" )),
		("crossbow", new( "m700", "m700", "sniper", "m700", "rifle", Crosshairs.Pistol, "weapons/crossbow/fire1.wav" )),
		("sniper", new( "m700", "m700", "sniper", "m700", "rifle", Crosshairs.Pistol, "weapons/crossbow/fire1.wav" )),
		("frag", new( "grenade", "he_grenade", "grenade", "grenade", "holditem", Crosshairs.Grenade )),
		("grenade", new( "grenade", "he_grenade", "grenade", "grenade", "holditem", Crosshairs.Grenade )),
		("rpg", new( "rpg", "recoillessrifle", "rpg", "ashford_r_7", "rpg", Crosshairs.Rpg, "weapons/rpg/rocketfire1.wav" ))
	};

	// returns what to show for a weapon class, or null if nothing resembles it
	public static WeaponStandIn ForWeapon( string class_name )
	{
		return WEAPON_MODELS.FirstOrDefault( weapon => class_name.Contains( weapon.Word, System.StringComparison.OrdinalIgnoreCase ) ).Weapon;
	}
}
