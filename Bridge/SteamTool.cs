using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace TerrysMod;

// valve's steamcmd, which gets addons from gmod's workshop for those whose steam account has no gmod
public static class SteamTool
{
	private const string TOOL = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip";
	private const string DETAILS = "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";
	private const string PROGRAM = "steamcmd.exe";
	private const int GMOD_APP = 4000;
	private const int FOUND = 1;
	private const int POLL_MS = 250;
	private const int MAX_ASKED = 100;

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

	// returns the folder of an addon and when it was made, throwing if it cannot be had
	public static async Task<(string Place, uint Version)> Download( ulong id, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var (size, version) = await GetDetails( id, stop );
		var place = Path.Combine( workshop, "content", $"{GMOD_APP}", $"{id}" );
		var mark = Path.Combine( folder, $"{id}.version" );

		await turn.WaitAsync( stop );

		try
		{
			if ( Directory.Exists( place ) && File.Exists( mark ) && File.ReadAllText( mark ) == $"{version}" )
				return (place, version);

			await Install( stop );

			for ( var i = 1; !await DownloadItem( id, size, on_progress, stop ); i++ )
			{
				if ( i == ATTEMPTS )
					throw new InvalidOperationException( $"steamcmd could not get {id}" );
			}

			File.WriteAllText( mark, $"{version}" );
			return (place, version);
		}
		finally
		{
			turn.Release();
		}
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
		File.Delete( Path.Combine( folder, $"{id}.version" ) );
		Directory.Delete( Path.Combine( workshop, "content", $"{GMOD_APP}", $"{id}" ), true );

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

	// has steamcmd download an addon, returning false if it did not
	private static async Task<bool> DownloadItem( ulong id, ulong size, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var received = 0ul;
		var partial = Path.Combine( workshop, "downloads", $"{GMOD_APP}", $"{id}" );

		var output = await Run( ["+login", "anonymous", "+workshop_download_item", $"{GMOD_APP}", $"{id}", "+quit"], () =>
		{
			// what is whole is moved elsewhere
			received = Math.Max( received, GetSize( partial ) );
			on_progress( received, size );
		}, stop );

		return output.Contains( $"Downloaded item {id} " );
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
