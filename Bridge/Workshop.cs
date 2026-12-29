namespace TerrysMod;

// an addon's file and when it was made, without a path if the game has it already; discard deletes a copy that only the game needed, which is never one of steam's own
public sealed record WorkshopFile( string Path, uint Version, Action Discard );

// addons from gmod's workshop, downloaded by steamcmd, or by the player's steam if it has them or they are private
public sealed class Workshop
{
	private const int POLL_MS = 250;
	private const int START_TIMEOUT_MS = 30000;
	private const int STALLED_MS = 120000;

	// steam says nothing about removed addons, but the account may own a private one
	private const int HIDDEN_TIMEOUT_MS = 3000;
	private const uint INSTALLED = 4;

	// it needs an update, is being downloaded or will be
	private const uint UNFINISHED = 8 | 16 | 32;

	// few enough not to fill the disk of someone who stops joining
	private const int ADDONS_AHEAD = 5;

	private readonly SteamUser steam;

	private Workshop( SteamUser steam )
	{
		this.steam = steam;
	}

	// returns the first of some addons, given with the versions the game has or 0, along with getting the next ones, throwing if it cannot be had
	public static async Task<WorkshopFile> Download( IReadOnlyList<(ulong Id, uint Version)> wanted, Func<SteamUser> steam, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var (id, own) = wanted[0];
		var newest = await SteamTool.GetVersions( wanted.Select( addon => addon.Id ), stop );
		var version = newest.GetValueOrDefault( id );

		// one that is private or removed by now stays as the game has it
		if ( own != 0 && (version == 0 || version == own) )
			return new WorkshopFile( null, own, () => { } );

		if ( version != 0 && FindOwn( id, version, steam ) is { } ready )
			return new WorkshopFile( ready, version, () => { } );

		if ( version != 0 )
		{
			try
			{
				var next = wanted.Skip( 1 ).Where( addon => newest.GetValueOrDefault( addon.Id, addon.Version ) != addon.Version ).Select( addon => addon.Id ).Take( ADDONS_AHEAD );
				var (folder, _) = await SteamTool.Download( id, next, on_progress, stop );
				return new WorkshopFile( RequireFile( id, folder ), version, () => SteamTool.Delete( id ) );
			}
			catch ( Exception error ) when ( error is InvalidOperationException or HttpRequestException )
			{
				Console.WriteLine( $"{error.Message}, trying with the player's steam" );
			}
		}

		var (place, made) = await new Workshop( steam() ).Download( id, version, on_progress, stop );
		return new WorkshopFile( RequireFile( id, place ), version == 0 ? made : version, () => { } );
	}

	// returns the file of an addon the player's own steam has, or null
	private static string FindOwn( ulong id, uint version, Func<SteamUser> steam )
	{
		try
		{
			var own = new Workshop( steam() );
			return own.IsReady( id, version ) ? FindFile( own.steam.GetItemPlace( id ).Path ) : null;
		}
		catch ( InvalidOperationException )
		{
			return null;
		}
	}

	// has the player's steam get an addon, returning its folder and when it was made
	private async Task<(string Place, uint Version)> Download( ulong id, uint version, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		if ( IsReady( id, version ) )
			return steam.GetItemPlace( id );

		if ( !steam.DownloadItem( id, true ) )
			throw new InvalidOperationException( $"steam refused to download {id}" );

		var timeout = version != 0 ? START_TIMEOUT_MS : HIDDEN_TIMEOUT_MS;
		var before = 0ul;
		var idle = 0;

		while ( !IsReady( id, version ) )
		{
			await Task.Delay( POLL_MS, stop );
			steam.Update();
			var (received, total) = steam.GetItemProgress( id );
			idle = received == before ? idle + POLL_MS : 0;
			before = received;

			// steam may think that what it has is the newest, or not say that it is done while it is busy with others
			if ( idle > timeout && IsHere( id ) )
				break;

			if ( idle > (received == 0 ? timeout : STALLED_MS) )
				throw new InvalidOperationException( $"steam does not get on with downloading {id}, it may be private or removed" );

			on_progress( received, total );
		}

		return steam.GetItemPlace( id );
	}

	// returns true if steam has all of an addon, and not one older than a version
	private bool IsReady( ulong id, uint version = 0 )
	{
		return (steam.GetItemState( id ) & (INSTALLED | UNFINISHED)) == INSTALLED && IsHere( id ) && steam.GetItemPlace( id ).Version >= version;
	}

	// returns true if an addon is on the disk, as steam does not notice when it was deleted
	private bool IsHere( ulong id )
	{
		if ( (steam.GetItemState( id ) & INSTALLED) == 0 )
			return false;

		try
		{
			return FindFile( steam.GetItemPlace( id ).Path ) is not null;
		}
		catch ( InvalidOperationException )
		{
			return false;
		}
	}

	// returns the package in an item's folder, throwing if there is none
	private static string RequireFile( ulong id, string place )
	{
		return FindFile( place ) ?? throw new InvalidOperationException( $"{id} has no addon file" );
	}

	// returns the package in an item's folder, or the item itself if it is an old one that is a single file
	private static string FindFile( string place )
	{
		if ( File.Exists( place ) )
			return place;

		return Directory.Exists( place ) ? Directory.EnumerateFiles( place ).FirstOrDefault( file => file.EndsWith( ".gma" ) || file.EndsWith( ".bin" ) ) : null;
	}
}
