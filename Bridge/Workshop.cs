namespace TerrysMod;

// an addon's file and when it was made, without a path if the game has it already; discard deletes a copy that only the game needed
public sealed record WorkshopFile( string Path, uint Version, Action Discard );

// addons from gmod's workshop, downloaded by steam for the signed in account, or by steamcmd for one without gmod
public sealed class Workshop
{
	private const int POLL_MS = 250;
	private const int START_TIMEOUT_MS = 30000;

	// steam says nothing about removed addons, but the account may own a private one
	private const int HIDDEN_TIMEOUT_MS = 3000;
	private const uint SUBSCRIBED = 1;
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

	// returns the first of some addons, given with the versions the game has or 0, while steam gets on with the next ones, throwing if it cannot be had
	public static async Task<WorkshopFile> Download( IReadOnlyList<(ulong Id, uint Version)> wanted, Func<SteamUser> steam, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var (id, own) = wanted[0];
		var newest = await SteamTool.GetVersions( wanted.Select( addon => addon.Id ), stop );
		var version = newest.GetValueOrDefault( id );

		// one that is private or removed by now stays as the game has it
		if ( own != 0 && (version == 0 || version == own) )
			return new WorkshopFile( null, own, () => { } );

		var next = wanted.Skip( 1 ).Where( addon => addon.Version == 0 || newest.GetValueOrDefault( addon.Id, addon.Version ) != addon.Version ).Select( addon => addon.Id ).Take( ADDONS_AHEAD );
		string place;
		uint made;
		Action discard;

		try
		{
			var account = steam();
			(place, made) = await new Workshop( account ).Download( id, version, next, on_progress, stop );
			discard = () => Discard( account, id, place );
		}
		catch ( InvalidOperationException error )
		{
			Console.WriteLine( $"{error.Message}, trying without an account" );
			(place, made) = await SteamTool.Download( id, on_progress, stop );
			discard = () => SteamTool.Delete( id );
		}

		return new WorkshopFile( FindFile( place ) ?? throw new InvalidOperationException( $"{id} has no addon file" ), version == 0 ? made : version, discard );
	}

	// deletes steam's copy, unless the player has the addon in their own gmod
	private static void Discard( SteamUser steam, ulong id, string place )
	{
		if ( (steam.GetItemState( id ) & SUBSCRIBED) == 0 )
			WorkshopCopies.Delete( id, place );
	}

	// has steam get an addon, returning its folder and when it was made
	private async Task<(string Place, uint Version)> Download( ulong id, uint version, IEnumerable<ulong> next, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		foreach ( var later in next.Where( later => !IsReady( later ) ) )
		{
			Request( later, false );
		}

		if ( IsReady( id, version ) )
			return steam.GetItemPlace( id );

		if ( !Request( id, true ) )
			throw new InvalidOperationException( $"steam refused to download {id}" );

		var timeout = version != 0 ? START_TIMEOUT_MS : HIDDEN_TIMEOUT_MS;
		var idle = 0;

		while ( !IsReady( id, version ) )
		{
			await Task.Delay( POLL_MS, stop );
			steam.Update();
			var (received, total) = steam.GetItemProgress( id );
			idle = received == 0 ? idle + POLL_MS : 0;

			// steam may think that what it has is the newest
			if ( idle > timeout && IsReady( id ) )
				break;

			if ( idle > timeout )
				throw new InvalidOperationException( $"steam did not start downloading {id}, it may be private or removed" );

			on_progress( received, total );
		}

		return steam.GetItemPlace( id );
	}

	private bool Request( ulong id, bool is_urgent )
	{
		if ( !IsHere( id ) )
			WorkshopCopies.Add( id );

		return steam.DownloadItem( id, is_urgent );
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

	// returns the package in an item's folder, or the item itself if it is an old one that is a single file
	private static string FindFile( string place )
	{
		if ( File.Exists( place ) )
			return place;

		return Directory.Exists( place ) ? Directory.EnumerateFiles( place ).FirstOrDefault( file => file.EndsWith( ".gma" ) || file.EndsWith( ".bin" ) ) : null;
	}
}
