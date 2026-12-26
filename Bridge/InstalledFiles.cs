using System.Text.RegularExpressions;

namespace TerrysMod;

// what the game may read of gmod and the dedicated server on this computer
public static partial class InstalledFiles
{
	// returns where a map or package is, preferring the dedicated server's, throwing if neither has it
	public static string Find( string path, Func<SteamUser> steam )
	{
		if ( !Shared().IsMatch( path ) )
			throw new InvalidOperationException( $"{path} is not a map or package" );

		var hosted = Path.Combine( HostedServer.Folder, "garrysmod", path );
		return File.Exists( hosted ) ? hosted : FindIn( Path.Combine( SteamUser.GetGameFolder( steam ), "garrysmod" ), path );
	}

	// returns where a package, list of phrases or captions, or particle file of the player's own gmod is, throwing if it is not there
	public static string FindOwn( string path, Func<SteamUser> steam )
	{
		return Own().IsMatch( path ) ? FindIn( SteamUser.GetGameFolder( steam ), path ) : throw new InvalidOperationException( $"{path} is not a package, list of phrases or captions, or particle file" );
	}

	private static string FindIn( string folder, string path )
	{
		var place = Path.Combine( folder, path );
		return File.Exists( place ) ? place : throw new InvalidOperationException( $"the installed garry's mod does not have {path}" );
	}

	[GeneratedRegex( @"\A(maps/[^/\\:]+\.bsp|\w+_(dir|\d{3})\.vpk)\z" )]
	private static partial Regex Shared();

	[GeneratedRegex( @"\A((garrysmod|sourceengine)/\w+_(dir|\d{3})\.vpk|garrysmod/(resource/localization/[\w-]+/\w+\.properties|particles/\w+\.(pcf|txt)|resource/closecaption_english\.dat))\z" )]
	private static partial Regex Own();
}
