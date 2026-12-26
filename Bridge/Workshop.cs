namespace TerrysMod;

// addons from gmod's workshop, downloaded by steam for the signed in account, or by steamcmd for one without gmod
public sealed class Workshop
{
	private const int POLL_MS = 250;
	private const int START_TIMEOUT_MS = 30000;

	// steam says nothing about removed addons, but the account may own a private one
	private const int HIDDEN_TIMEOUT_MS = 3000;
	private const uint INSTALLED = 4;
	private const uint NEEDS_UPDATE = 8;

	private readonly SteamUser steam;

	private Workshop( SteamUser steam )
	{
		this.steam = steam;
	}

	// returns an addon's file and when it was made, throwing if it cannot be had, while steam gets on with the next ones
	public static async Task<(string Path, uint Version)> Download( ulong id, ulong[] next, Func<SteamUser> steam, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var (place, version) = await GetPlace( id, next, steam, on_progress, stop );
		return (FindFile( place ) ?? throw new InvalidOperationException( $"{id} has no addon file" ), version);
	}

	private static async Task<(string Place, uint Version)> GetPlace( ulong id, ulong[] next, Func<SteamUser> steam, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		try
		{
			return await new Workshop( steam() ).Download( id, next, on_progress, stop );
		}
		catch ( InvalidOperationException error )
		{
			Console.WriteLine( $"{error.Message}, trying without an account" );
			return await SteamTool.Download( id, on_progress, stop );
		}
	}

	// has steam get an addon, returning its folder and when it was made
	private async Task<(string Place, uint Version)> Download( ulong id, ulong[] next, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		foreach ( var later in next.Where( later => !IsReady( later ) ) )
		{
			steam.DownloadItem( later, false );
		}

		if ( IsReady( id ) )
			return steam.GetItemPlace( id );

		if ( !steam.DownloadItem( id, true ) )
			throw new InvalidOperationException( $"steam refused to download {id}" );

		var timeout = await SteamTool.IsPublic( id, stop ) ? START_TIMEOUT_MS : HIDDEN_TIMEOUT_MS;
		var idle = 0;

		while ( !IsReady( id ) )
		{
			await Task.Delay( POLL_MS, stop );
			steam.Update();
			var (received, total) = steam.GetItemProgress( id );
			idle = received == 0 ? idle + POLL_MS : 0;

			if ( idle > timeout )
				throw new InvalidOperationException( $"steam did not start downloading {id}, it may be private or removed" );

			on_progress( received, total );
		}

		return steam.GetItemPlace( id );
	}

	private bool IsReady( ulong id )
	{
		return (steam.GetItemState( id ) & (INSTALLED | NEEDS_UPDATE)) == INSTALLED;
	}

	// returns the package in an item's folder, or the item itself if it is an old one that is a single file
	private static string FindFile( string place )
	{
		if ( File.Exists( place ) )
			return place;

		return Directory.Exists( place ) ? Directory.EnumerateFiles( place ).FirstOrDefault( file => file.EndsWith( ".gma" ) || file.EndsWith( ".bin" ) ) : null;
	}
}
