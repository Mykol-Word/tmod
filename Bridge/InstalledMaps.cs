namespace TerrysMod;

// the maps of gmod on this computer, which servers expect players to have
public static class InstalledMaps
{
	private const string FOLDER = "maps/";
	private const string EXTENSION = ".bsp";

	// returns where a map is by gmod's path, throwing if it is not here or not a map
	public static string Find( string path, SteamUser steam )
	{
		var name = Path.GetFileName( path );

		if ( path != $"{FOLDER}{name}" || Path.GetExtension( name ) != EXTENSION )
			throw new InvalidOperationException( $"{path} is not a map" );

		var place = Path.Combine( steam.GetGameFolder(), "garrysmod", FOLDER, name );
		return File.Exists( place ) ? place : throw new InvalidOperationException( $"the installed garry's mod does not have {name}" );
	}
}
