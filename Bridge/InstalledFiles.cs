using System.Text.RegularExpressions;

namespace TerrysMod;

// the maps and packages of the dedicated server and gmod on this computer, which servers expect players to have
public static partial class InstalledFiles
{
	// returns where a file is by gmod's path, throwing if it is not here or neither a map nor a package
	public static string Find( string path, Func<SteamUser> steam )
	{
		if ( !Allowed().IsMatch( path ) )
			throw new InvalidOperationException( $"{path} is not a map or package" );

		var hosted = Path.Combine( HostedServer.Folder, "garrysmod", path );

		if ( File.Exists( hosted ) )
			return hosted;

		var place = Path.Combine( steam().GetGameFolder(), "garrysmod", path );
		return File.Exists( place ) ? place : throw new InvalidOperationException( $"the installed garry's mod does not have {path}" );
	}

	[GeneratedRegex( @"\A(maps/[^/\\:]+\.bsp|\w+_(dir|\d{3})\.vpk)\z" )]
	private static partial Regex Allowed();
}
