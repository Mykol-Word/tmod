// finds the names players know weapons by
public static class WeaponNames
{
	private const string PREFIX = "weapon_";

	// returns the name an addon gives its weapon, or else one made from its class
	public static string Find( string class_name, LuaFiles lua )
	{
		if ( LuaText.FindField( lua, "weapons", class_name, "SWEP", "PrintName" ) is { Length: > 0 } given && !given.StartsWith( '#' ) )
			return given;

		return (class_name.StartsWith( PREFIX ) ? class_name[PREFIX.Length..] : class_name).Replace( '_', ' ' );
	}
}
