using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

// the files in the packages of the player's own gmod, for what s&box leaves out when it reads them itself
public static class InstalledPackages
{
	// in the order gmod looks through them
	private static readonly string[] PACKAGES = ["garrysmod/garrysmod", "sourceengine/hl2_misc", "sourceengine/content_hl2", "sourceengine/content_cstrike", "garrysmod/fallbacks"];

	private const string PHRASE_FOLDER = "resource/localization/en";
	private static readonly string[] PHRASES = ["community", "context", "entities", "hints", "main_menu", "postprocessing", "spawnmenu", "tool"];

	private static readonly SemaphoreSlim turn = new( 1 );
	private static Dictionary<string, VpkIndex> indexes;
	private static BridgeConnection bridge;
	private static string open = "";

	// gmod's own names and explanations, which are beside its packages
	public static MemoryFiles Phrases { get; } = new();

	// reads the lists of files and the phrases once, which leaves this empty if there is no gmod
	public static async Task Open()
	{
		if ( !PlayerSettings.UsesInstalledGmod || !InstalledGmod.IsInstalled )
			return;

		Close();
		bridge = new BridgeConnection();

		try
		{
			await bridge.Connect( PairingCode.Load() );

			if ( indexes is not null )
				return;

			var read = new Dictionary<string, VpkIndex>();

			foreach ( var package in PACKAGES )
			{
				var list = await Fetch( $"gmod/{package}_dir.vpk" );
				read[package] = await GameTask.RunInThreadAsync( () => new VpkIndex( list ) );
			}

			foreach ( var name in PHRASES )
			{
				var path = $"{PHRASE_FOLDER}/{name}.properties";
				Phrases.Add( path, await Fetch( $"gmod/garrysmod/{path}" ) );
			}

			indexes = read;
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not read the packages of the installed gmod: {error.Message}" );
		}
	}

	private static async Task<byte[]> Fetch( string source )
	{
		using var data = new MemoryStream();
		await bridge.CopyTo( await bridge.Fetch( source, null ), data );
		return data.ToArray();
	}

	// lets go of the packages until they are opened again
	public static void Close()
	{
		bridge?.Dispose();
		bridge = null;
		open = "";
	}

	// returns true if a package has a file
	public static bool Has( string path )
	{
		return bridge is { IsConnected: true } && PlayerSettings.UsesInstalledGmod && Find( path ) is not null;
	}

	// returns a file, or null if no package has it
	public static async Task<byte[]> Read( string path )
	{
		if ( !Has( path ) )
			return null;

		var (package, entry) = Find( path ).Value;
		await turn.WaitAsync();

		try
		{
			var archive = $"gmod/{package}_{(entry.Archive == VpkIndex.OWN ? "dir" : $"{entry.Archive:000}")}.vpk";

			if ( archive != open )
				await bridge.Fetch( archive, null );

			open = archive;
			var contents = new byte[entry.Start.Length + entry.Length];
			entry.Start.CopyTo( contents, 0 );
			var offset = entry.Offset + (entry.Archive == VpkIndex.OWN ? indexes[package].End : 0L);

			for ( var done = entry.Start.Length; done < contents.Length; )
			{
				var piece = await bridge.Read( offset + done - entry.Start.Length, contents.Length - done );

				if ( piece.Length == 0 )
					throw new InvalidDataException( $"{path} is not where its package says" );

				piece.CopyTo( contents, done );
				done += piece.Length;
			}

			return contents;
		}
		catch
		{
			open = "";
			throw;
		}
		finally
		{
			turn.Release();
		}
	}

	private static (string Package, VpkEntry Entry)? Find( string path )
	{
		foreach ( var package in indexes is null ? [] : PACKAGES )
		{
			if ( indexes[package].Find( path ) is { } entry )
				return (package, entry);
		}

		return null;
	}
}
