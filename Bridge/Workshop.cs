namespace TerrysMod;

// addons from gmod's workshop, downloaded by steam for the signed in account
public sealed class Workshop
{
	private const int POLL_MS = 250;
	private const int START_TIMEOUT_MS = 30000;
	private const uint INSTALLED = 4;
	private const uint NEEDS_UPDATE = 8;

	private readonly SteamUser steam;

	public Workshop( SteamUser steam )
	{
		this.steam = steam;
	}

	// returns an addon's file and when it was made, throwing if steam cannot get it
	public async Task<(string Path, uint Version)> Download( ulong id, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		if ( !IsReady( id ) && !steam.DownloadItem( id ) )
			throw new InvalidOperationException( $"steam refused to download {id}" );

		var idle = 0;

		while ( !IsReady( id ) )
		{
			await Task.Delay( POLL_MS, stop );
			steam.Update();
			var (received, total) = steam.GetItemProgress( id );
			idle = received == 0 ? idle + POLL_MS : 0;

			if ( idle > START_TIMEOUT_MS )
				throw new InvalidOperationException( $"steam did not start downloading {id}, it may be private or removed" );

			on_progress( received, total );
		}

		var (place, version) = steam.GetItemPlace( id );
		return (FindFile( place ) ?? throw new InvalidOperationException( $"{id} has no addon file" ), version);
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
