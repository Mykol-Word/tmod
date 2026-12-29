using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace TerrysMod;

// valve's steamcmd, which gets addons from gmod's workshop to a folder of its own, without an account
public static class SteamTool
{
	private const string TOOL = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip";
	private const string DETAILS = "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";
	private const string PROGRAM = "steamcmd.exe";
	private const int GMOD_APP = 4000;
	private const int FOUND = 1;
	private const int POLL_MS = 250;
	private const int MAX_ASKED = 100;
	private const int STALLED_MS = 300000;

	// joining asks about the same addons one after the other
	private static readonly TimeSpan KNOWN_FOR = TimeSpan.FromMinutes( 5 );

	// it updates itself when it runs for the first time, and may stop after that
	private const int ATTEMPTS = 3;

	private static readonly string folder = Path.Combine( Pairing.Folder, "steamcmd" );
	private static readonly string workshop = Path.Combine( folder, "steamapps", "workshop" );
	private static readonly HttpClient client = new();
	private static readonly SemaphoreSlim turn = new( 1 );
	private static readonly ConcurrentDictionary<ulong, ItemDetails> known = new();

	// what steam says of an addon, and when
	private readonly record struct ItemDetails( bool IsPublic, ulong Size, uint Version, DateTime Asked );

	// returns the folder of an addon and when it was made, also getting others that are wanted next, throwing if it cannot be had
	public static async Task<(string Place, uint Version)> Download( ulong id, IEnumerable<ulong> next, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var (_, version) = await GetDetails( id, stop );
		await turn.WaitAsync( stop );

		try
		{
			if ( IsHere( id ) )
				return (FindPlace( id ), version);

			await Install( stop );
			var wanted = next.Where( later => known.TryGetValue( later, out var details ) && details.IsPublic && !IsHere( later ) ).Prepend( id ).ToList();

			for ( var i = 1; !await DownloadItems( wanted, on_progress, stop ); i++ )
			{
				if ( i == ATTEMPTS )
					throw new InvalidOperationException( $"steamcmd could not get {id}" );
			}

			return (FindPlace( id ), version);
		}
		finally
		{
			turn.Release();
		}
	}

	private static string FindPlace( ulong id ) => Path.Combine( workshop, "content", $"{GMOD_APP}", $"{id}" );
	private static string FindMark( ulong id ) => Path.Combine( folder, $"{id}.version" );

	// returns true if the newest version of an addon steam was asked about is here
	private static bool IsHere( ulong id )
	{
		return Directory.Exists( FindPlace( id ) ) && File.Exists( FindMark( id ) ) && File.ReadAllText( FindMark( id ) ) == $"{known[id].Version}";
	}

	// installs a program that is free to all to a folder, or brings it up to date, reporting how many bytes are there
	public static async Task InstallApp( int app, string place, Action<ulong> on_progress )
	{
		await turn.WaitAsync();

		try
		{
			await Install( default );
			var mark = $"Success! App '{app}'";

			for ( var i = 1; !(await Run( ["+force_install_dir", place, "+login", "anonymous", "+app_update", $"{app}", "+quit"], () => on_progress( GetSize( place ) ), default )).Contains( mark ); i++ )
			{
				if ( i == ATTEMPTS )
					throw new InvalidOperationException( $"steamcmd could not install {app}" );
			}
		}
		finally
		{
			turn.Release();
		}
	}

	// deletes the copy of an addon that was downloaded here
	public static void Delete( ulong id )
	{
		File.Delete( FindMark( id ) );
		Directory.Delete( FindPlace( id ), true );

		// steamcmd would take the addon to be here still
		File.Delete( Path.Combine( workshop, $"appworkshop_{GMOD_APP}.acf" ) );
	}

	// returns when each public addon was last changed, which is none if steam cannot be asked
	public static async Task<Dictionary<ulong, uint>> GetVersions( IEnumerable<ulong> ids, CancellationToken stop )
	{
		var wanted = ids.Distinct().ToList();

		try
		{
			foreach ( var group in wanted.Where( id => !known.TryGetValue( id, out var details ) || DateTime.UtcNow - details.Asked > KNOWN_FOR ).Chunk( MAX_ASKED ) )
			{
				await Ask( group, stop );
			}
		}
		catch ( HttpRequestException error )
		{
			Console.WriteLine( $"steam does not say which addons are new: {error.Message}" );
		}

		return wanted.Where( id => known.TryGetValue( id, out var details ) && details.IsPublic ).ToDictionary( id => id, id => known[id].Version );
	}

	// returns an addon's size and when it was last changed, throwing if it is not a public one of gmod's
	private static async Task<(ulong Size, uint Version)> GetDetails( ulong id, CancellationToken stop )
	{
		await Ask( [id], stop );
		return known.TryGetValue( id, out var details ) && details.IsPublic ? (details.Size, details.Version) : throw new InvalidOperationException( $"{id} is not a public addon of gmod's workshop" );
	}

	// asks steam about addons
	private static async Task Ask( ulong[] ids, CancellationToken stop )
	{
		var question = ids.Select( ( id, i ) => KeyValuePair.Create( $"publishedfileids[{i}]", $"{id}" ) ).Prepend( KeyValuePair.Create( "itemcount", $"{ids.Length}" ) );
		using var response = await client.PostAsync( DETAILS, new FormUrlEncodedContent( question ), stop );
		response.EnsureSuccessStatusCode();
		using var answer = JsonDocument.Parse( await response.Content.ReadAsStringAsync( stop ) );

		foreach ( var details in answer.RootElement.GetProperty( "response" ).GetProperty( "publishedfiledetails" ).EnumerateArray() )
		{
			var is_public = details.GetProperty( "result" ).GetInt32() == FOUND && details.GetProperty( "consumer_app_id" ).GetInt32() == GMOD_APP;
			known[ulong.Parse( details.GetProperty( "publishedfileid" ).GetString() )] = is_public
				? new ItemDetails( true, ulong.Parse( details.GetProperty( "file_size" ).ToString() ), details.GetProperty( "time_updated" ).GetUInt32(), DateTime.UtcNow )
				: new ItemDetails( false, 0, 0, DateTime.UtcNow );
		}
	}

	// gets steamcmd if it is not here yet
	private static async Task Install( CancellationToken stop )
	{
		if ( File.Exists( Path.Combine( folder, PROGRAM ) ) )
			return;

		Console.WriteLine( "getting steamcmd from valve" );
		Directory.CreateDirectory( folder );
		using var packed = new ZipArchive( new MemoryStream( await client.GetByteArrayAsync( TOOL, stop ) ) );
		packed.GetEntry( PROGRAM ).ExtractToFile( Path.Combine( folder, PROGRAM ), true );
	}

	// has steamcmd download addons, returning false if it did not get the first
	private static async Task<bool> DownloadItems( IReadOnlyList<ulong> ids, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var total = ids.Aggregate( 0ul, ( sum, id ) => sum + known[id].Size );
		var received = 0ul;
		var before = 0ul;
		var moved = Environment.TickCount64;
		var words = ids.SelectMany( id => new[] { "+workshop_download_item", $"{GMOD_APP}", $"{id}" } );

		var output = await Run( ["+login", "anonymous", .. words, "+quit"], () =>
		{
			// it brings itself up to date first, and what is whole is moved elsewhere
			var size = GetSize( folder );

			if ( size != before )
				(before, moved) = (size, Environment.TickCount64);

			if ( Environment.TickCount64 - moved > STALLED_MS )
				throw new InvalidOperationException( $"steamcmd does not get on with downloading {ids[0]}" );

			var here = ids.Aggregate( 0ul, ( sum, id ) => sum + Math.Max( GetSize( Path.Combine( workshop, "downloads", $"{GMOD_APP}", $"{id}" ) ), GetSize( FindPlace( id ) ) ) );
			received = Math.Min( Math.Max( received, here ), total );
			on_progress( received, total );
		}, stop );

		foreach ( var id in ids.Where( id => output.Contains( $"Downloaded item {id} " ) ) )
		{
			File.WriteAllText( FindMark( id ), $"{known[id].Version}" );
		}

		return IsHere( ids[0] );
	}

	// runs steamcmd to its end and returns what it printed, calling back while it works
	private static async Task<string> Run( string[] words, Action on_wait, CancellationToken stop )
	{
		var start = new ProcessStartInfo( Path.Combine( folder, PROGRAM ) ) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardInput = true, CreateNoWindow = true };

		foreach ( var word in words )
		{
			start.ArgumentList.Add( word );
		}

		using var process = Process.Start( start );
		ProcessGroup.Add( process );
		process.StandardInput.Close();
		var output = process.StandardOutput.ReadToEndAsync( stop );

		try
		{
			while ( !process.HasExited )
			{
				await Task.Delay( POLL_MS, stop );
				on_wait();
			}
		}
		finally
		{
			if ( !process.HasExited )
				process.Kill( true );
		}

		return await output;
	}

	// returns how many bytes are in a folder that is still being filled
	private static ulong GetSize( string place )
	{
		try
		{
			return Directory.Exists( place ) ? (ulong)new DirectoryInfo( place ).EnumerateFiles( "*", SearchOption.AllDirectories ).Sum( file => file.Length ) : 0;
		}
		catch ( IOException )
		{
			return 0;
		}
	}
}
