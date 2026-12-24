// picks shipped models to show in place of gmod's, until those can be read
public static class StandIn
{
	private const string BOX = "models/dev/box.vmdl";
	private const string PROP_FOLDER = "models/citizen_props";

	private static readonly (string Word, string Model)[] PROPS =
	{
		("explosive", "gritbin01_combined"),
		("cardboard", "cardboardbox01"),
		("crate", "crate01"),
		("office", "chair04blackleather"),
		("chair", "chair01"),
		("dumpster", "gritbin01_combined"),
		("trashbin", "trashcan01"),
		("trashcan", "trashcan01"),
		("trashbag", "trashbag02"),
		("drum", "trashcan02"),
		("barrel", "trashcan02"),
		("trafficcone", "roadcone01"),
		("concrete_barrier", "concreteroaddivider01"),
		("wheel", "wheel01"),
		("tire", "wheel01"),
		("sink", "bathroomsink01"),
		("stove", "oldoven"),
		("popcan", "sodacan01"),
		("coffeemug", "coffeemug01"),
		("balloon", "balloonregular01"),
		("ball", "beachball")
	};

	private static readonly (string Word, WeaponStandIn Weapon)[] WEAPONS =
	{
		("physgun", new( "physgun", "physgun", "physgun", "physgun", "physgun", 77 )),
		("physcannon", new( "physgun", "physgun", "physgun", "physgun", "physgun", 77 )),
		("tool", new( "toolgun", "toolgun", "toolgun", "toolgun", "pistol" )),
		("crowbar", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons" )),
		("stunstick", new( "crowbar", "crowbar", "crowbar", "crowbar", "melee_weapons" )),
		("pistol", new( "usp", "usp", "usp", "up_45", "pistol" )),
		("357", new( "magnum", "magnum", "revolver", "ironwood__357", "pistol" )),
		("smg", new( "mp5", "mp5", "mp5", "sg_5", "rifle" )),
		("ar2", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle" )),
		("rifle", new( "m4a1", "m4a1", "m4a1", "ar_4", "rifle" )),
		("shotgun", new( "shotgun", "spaghellim4", "shotgun", "spaghelli_m4", "shotgun" )),
		("crossbow", new( "m700", "m700", "sniper", "m700", "rifle" )),
		("sniper", new( "m700", "m700", "sniper", "m700", "rifle" )),
		("frag", new( "grenade", "he_grenade", "grenade", "grenade", "holditem" )),
		("grenade", new( "grenade", "he_grenade", "grenade", "grenade", "holditem" )),
		("rpg", new( "rpg", "recoillessrifle", "rpg", "ashford_r_7", "rpg" ))
	};

	// returns a model that resembles the one at a gmod path, or a plain box
	public static Model ForProp( string path )
	{
		return Model.Load( FindProp( path ) ?? BOX );
	}

	// returns the path of a model that resembles the one at a gmod path, or null if none does
	public static string FindProp( string path )
	{
		var match = PROPS.FirstOrDefault( prop => path.Contains( prop.Word, System.StringComparison.OrdinalIgnoreCase ) );
		return match.Model is null ? null : $"{PROP_FOLDER}/{match.Model}.vmdl";
	}

	// returns what to show for a weapon class, or null if nothing resembles it
	public static WeaponStandIn ForWeapon( string class_name )
	{
		return WEAPONS.FirstOrDefault( weapon => class_name.Contains( weapon.Word, System.StringComparison.OrdinalIgnoreCase ) ).Weapon;
	}

	// returns where to put a model so that it fills a box, in the box's own space
	public static Transform Fit( Model model, BBox box )
	{
		var size = model.Bounds.Size;
		var scale = new Vector3( Ratio( box.Size.x, size.x ), Ratio( box.Size.y, size.y ), Ratio( box.Size.z, size.z ) );
		return new Transform( box.Center - model.Bounds.Center * scale, Rotation.Identity, scale );
	}

	// returns how much to stretch one side by, leaving sides without a size alone
	private static float Ratio( float wanted, float actual )
	{
		return wanted > 0 && actual > 0 ? wanted / actual : 1;
	}
}
