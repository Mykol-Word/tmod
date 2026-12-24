// reads how much ammo a weapon and its owner have
public static class WeaponAmmo
{
	private const int NO_TYPE = 511;

	// returns how many shots are loaded, or -1 if the weapon has no clip
	public static int GetClip( Entity weapon )
	{
		// the server sends one more than is loaded, so that zero can mean no clip
		return weapon.GetInt( "m_iClip1" ) - 1;
	}

	// returns true if the weapon needs ammo to fire
	public static bool UsesAmmo( Entity weapon )
	{
		return IsType( weapon.GetInt( "m_iPrimaryAmmoType" ) );
	}

	// returns true if the weapon's second attack needs ammo of its own
	public static bool UsesSecondary( Entity weapon )
	{
		return IsType( weapon.GetInt( "m_iSecondaryAmmoType" ) );
	}

	// returns how much ammo the player carries for a weapon, besides what is loaded
	public static int GetReserve( Entity player, Entity weapon )
	{
		return GetCarried( player, weapon.GetInt( "m_iPrimaryAmmoType" ) );
	}

	// returns how much ammo the player carries for a weapon's second attack
	public static int GetSecondary( Entity player, Entity weapon )
	{
		return GetCarried( player, weapon.GetInt( "m_iSecondaryAmmoType" ) );
	}

	private static bool IsType( int type )
	{
		return type is > 0 and < NO_TYPE;
	}

	private static int GetCarried( Entity player, int type )
	{
		return IsType( type ) ? player.GetInt( $"m_iAmmo.{type:000}" ) : 0;
	}
}
