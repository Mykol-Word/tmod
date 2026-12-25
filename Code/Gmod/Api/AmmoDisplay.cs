// the numbers a scripted weapon wants on the screen instead of its ammo, where -1 is none
public sealed record AmmoDisplay( bool IsShown, int Clip, int Reserve, int Secondary )
{
	private const int NONE = -1;

	// returns what a weapon's script says about it, or null to show what is loaded and carried
	public static AmmoDisplay Read( ClientLua lua )
	{
		if ( lua.Weapon.Call( "CustomAmmoDisplay" ).Table is not { } table )
			return null;

		int Get( string key )
		{
			return table[key].TryNumber( out var number ) ? (int)number : NONE;
		}

		return new AmmoDisplay( table["Draw"].IsTrue, Get( "PrimaryClip" ), Get( "PrimaryAmmo" ), Get( "SecondaryAmmo" ) );
	}
}
