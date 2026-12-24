using Sandbox.Citizen;

// the citizen only ships with the older kind of animation graph that this helper drives
#pragma warning disable CS0618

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

	private static readonly (string Word, WeaponStandIn Weapon)[] WEAPON_MODELS =
	{
		("physgun", new( "physgun/w_physgun", CitizenAnimationHelper.HoldTypes.Physgun )),
		("physcannon", new( "physgun/w_physgun", CitizenAnimationHelper.HoldTypes.Physgun )),
		("tool", new( "toolgun/w_toolgun", CitizenAnimationHelper.HoldTypes.Pistol )),
		("crowbar", new( "crowbar/w_crowbar", CitizenAnimationHelper.HoldTypes.Swing )),
		("stunstick", new( "crowbar/w_crowbar", CitizenAnimationHelper.HoldTypes.Swing )),
		("pistol", new( "usp/w_usp", CitizenAnimationHelper.HoldTypes.Pistol )),
		("357", new( "magnum/w_magnum", CitizenAnimationHelper.HoldTypes.Pistol )),
		("smg", new( "mp5/w_mp5", CitizenAnimationHelper.HoldTypes.Rifle )),
		("ar2", new( "m4a1/w_m4a1", CitizenAnimationHelper.HoldTypes.Rifle )),
		("rifle", new( "m4a1/w_m4a1", CitizenAnimationHelper.HoldTypes.Rifle )),
		("shotgun", new( "shotgun/w_spaghellim4", CitizenAnimationHelper.HoldTypes.Shotgun )),
		("crossbow", new( "m700/w_m700", CitizenAnimationHelper.HoldTypes.Rifle )),
		("sniper", new( "m700/w_m700", CitizenAnimationHelper.HoldTypes.Rifle )),
		("frag", new( "grenade/w_he_grenade", CitizenAnimationHelper.HoldTypes.HoldItem )),
		("grenade", new( "grenade/w_he_grenade", CitizenAnimationHelper.HoldTypes.HoldItem )),
		("rpg", new( "rpg/w_recoillessrifle", CitizenAnimationHelper.HoldTypes.RPG ))
	};

	// returns a model that resembles the one at a gmod path, or a plain box
	public static Model ForProp( string path )
	{
		var match = PROPS.FirstOrDefault( prop => path.Contains( prop.Word, System.StringComparison.OrdinalIgnoreCase ) );
		return Model.Load( match.Model is null ? BOX : $"{PROP_FOLDER}/{match.Model}.vmdl" );
	}

	// returns what to show for a weapon class, or null if nothing resembles it
	public static WeaponStandIn ForWeapon( string class_name )
	{
		return WEAPON_MODELS.FirstOrDefault( weapon => class_name.Contains( weapon.Word, System.StringComparison.OrdinalIgnoreCase ) ).Weapon;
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
