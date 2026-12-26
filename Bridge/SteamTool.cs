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

	// it updates itself when it runs for the first time, and may stop after that
	private const int ATTEMPTS = 3;

	private static readonly string folder = Path.Combine( Pairing.Folder, "steamcmd" );
	private static readonly string workshop = Path.Combine( folder, "steamapps", "workshop" );
	private static readonly HttpClient client = new();
	private static readonly SemaphoreSlim turn = new( 1 );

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

			if ( !File.Exists( Path.Combine( folder, PROGRAM ) ) )
				await Install( stop );

			for ( var i = 1; !await Run( id, size, on_progress, stop ); i++ )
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

	// returns false if steam says that an addon is private or removed
	public static async Task<bool> IsPublic( ulong id, CancellationToken stop )
	{
		try
		{
			await GetDetails( id, stop );
			return true;
		}
		catch ( InvalidOperationException )
		{
			return false;
		}
		catch ( HttpRequestException )
		{
			return true;
		}
	}

	// returns an addon's size and when it was last changed, throwing if it is not a public one of gmod's
	private static async Task<(ulong Size, uint Version)> GetDetails( ulong id, CancellationToken stop )
	{
		var question = new FormUrlEncodedContent( new Dictionary<string, string> { ["itemcount"] = "1", ["publishedfileids[0]"] = $"{id}" } );
		using var response = await client.PostAsync( DETAILS, question, stop );
		response.EnsureSuccessStatusCode();

		using var answer = JsonDocument.Parse( await response.Content.ReadAsStringAsync( stop ) );
		var details = answer.RootElement.GetProperty( "response" ).GetProperty( "publishedfiledetails" )[0];

		if ( details.GetProperty( "result" ).GetInt32() != FOUND || details.GetProperty( "consumer_app_id" ).GetInt32() != GMOD_APP )
			throw new InvalidOperationException( $"{id} is not a public addon of gmod's workshop" );

		return (ulong.Parse( details.GetProperty( "file_size" ).ToString() ), details.GetProperty( "time_updated" ).GetUInt32());
	}

	private static async Task Install( CancellationToken stop )
	{
		Console.WriteLine( "getting steamcmd from valve" );
		Directory.CreateDirectory( folder );
		using var packed = new ZipArchive( new MemoryStream( await client.GetByteArrayAsync( TOOL, stop ) ) );
		packed.GetEntry( PROGRAM ).ExtractToFile( Path.Combine( folder, PROGRAM ), true );
	}

	// has steamcmd download an addon, returning false if it did not
	private static async Task<bool> Run( ulong id, ulong size, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		var start = new ProcessStartInfo( Path.Combine( folder, PROGRAM ) ) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardInput = true, CreateNoWindow = true };

		foreach ( var word in new[] { "+login", "anonymous", "+workshop_download_item", $"{GMOD_APP}", $"{id}", "+quit" } )
		{
			start.ArgumentList.Add( word );
		}

		using var process = Process.Start( start );
		process.StandardInput.Close();
		var output = process.StandardOutput.ReadToEndAsync( stop );
		var received = 0ul;
		var partial = Path.Combine( workshop, "downloads", $"{GMOD_APP}", $"{id}" );

		try
		{
			while ( !process.HasExited )
			{
				await Task.Delay( POLL_MS, stop );

				// what is whole is moved elsewhere
				received = Math.Max( received, GetSize( partial ) );
				on_progress( received, size );
			}
		}
		finally
		{
			if ( !process.HasExited )
				process.Kill( true );
		}

		return (await output).Contains( $"Downloaded item {id} " );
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
