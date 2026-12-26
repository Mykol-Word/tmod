using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

// gets the files a server asks its players to have from the web and the workshop
public sealed class ServerDownloads
{
	private const string WORKSHOP_FOLDER = "gmod/workshop";
	private const long MAX_ADDON = 1024 * 1024 * 1024;
	private const string PACKAGE = ".gma";
	private const string URL_SETTING = "sv_downloadurl";
	private const string PACKED = ".bz2";
	private const uint GMA_MAGIC = 0x44414d47;
	private const int MAX_FILE = 512 * 1024 * 1024;

	private readonly BridgeConnection bridge;
	private readonly DownloadCache cache;
	private readonly Action<string> on_status;
	private Task last = Task.CompletedTask;

	public ServerDownloads( BridgeConnection bridge, DownloadCache cache, Action<string> on_status )
	{
		this.bridge = bridge;
		this.cache = cache;
		this.on_status = on_status;
	}

	// gets one file on a server's list, returning false if only the server itself might have it
	public async Task<bool> Fetch( string name, ContentFiles files, IReadOnlyDictionary<string, string> settings )
	{
		if ( name.EndsWith( PACKAGE ) && ulong.TryParse( name[..^PACKAGE.Length], NumberStyles.None, CultureInfo.InvariantCulture, out var id ) )
		{
			try
			{
				files.Add( await GetAddon( id ) );
			}
			catch ( Exception error )
			{
				Log.Warning( $"could not get workshop addon {id}: {error.Message}" );
			}

			return true;
		}

		var address = settings.GetValueOrDefault( URL_SETTING, "" ).Trim();
		return address != "" && await FetchFromWeb( $"{address.TrimEnd( '/' )}/{string.Join( '/', ContentPath.Clean( name ).Split( '/' ).Select( Uri.EscapeDataString ) )}", name );
	}

	// returns a workshop addon once those asked for before are here, since the bridge has one file ready at a time
	public Task<GmaArchive> GetAddon( ulong id )
	{
		return InTurn( () => OpenAddon( id ) );
	}

	private async Task<T> InTurn<T>( Func<Task<T>> get )
	{
		var before = last;
		var done = new TaskCompletionSource();
		last = done.Task;

		try
		{
			await before;
			return await get();
		}
		finally
		{
			done.SetResult();
		}
	}

	// returns a workshop addon, downloading it if this version is not here yet
	private async Task<GmaArchive> OpenAddon( ulong id )
	{
		on_status( $"getting workshop addon {id}" );
		var source = await bridge.Fetch( $"workshop/{id}", part => on_status( $"getting workshop addon {id}, {part:P0}" ) );
		var path = $"{WORKSHOP_FOLDER}/{id}_{source.Version}{PACKAGE}";

		if ( !IsWhole( path ) )
		{
			FileSystem.Data.CreateDirectory( WORKSHOP_FOLDER );

			foreach ( var old in FileSystem.Data.FindFile( WORKSHOP_FOLDER, $"{id}_*" ).ToList() )
			{
				FileSystem.Data.DeleteFile( $"{WORKSHOP_FOLDER}/{old}" );
			}

			await Save( source, path );
		}

		return new GmaArchive( FileSystem.Data.OpenRead( path ) );
	}

	// returns true if an addon is here, and not cut off by the game closing while it was stored
	private static bool IsWhole( string path )
	{
		if ( !FileSystem.Data.FileExists( path ) )
			return false;

		try
		{
			using var addon = new GmaArchive( FileSystem.Data.OpenRead( path ) );
			return true;
		}
		catch ( Exception error ) when ( error is InvalidDataException or EndOfStreamException )
		{
			Log.Info( $"getting {path} again: {error.Message}" );
			return false;
		}
	}

	// stores what the bridge fetched, under its real name only once it is whole
	private async Task Save( BridgeFile source, string path )
	{
		var partial = $"{path}.part";

		using ( var target = FileSystem.Data.OpenWrite( partial ) )
		{
			await bridge.CopyTo( source, target );
		}

		var contents = FileSystem.Data.OpenRead( partial );
		var is_packed = new BinaryReader( contents ).ReadUInt32() != GMA_MAGIC;
		contents.Position = 0;

		using ( contents )
		using ( var target = FileSystem.Data.OpenWrite( path ) )
		{
			// old addons are packed as a whole
			if ( is_packed )
				await GameTask.RunInThreadAsync( () => target.Write( Lzma.Decompress( ReadAll( contents ), MAX_ADDON ) ) );
			else
				await contents.CopyToAsync( target );
		}

		FileSystem.Data.DeleteFile( partial );
	}

	private static byte[] ReadAll( Stream stream )
	{
		var contents = new byte[stream.Length];
		stream.ReadExactly( contents );
		return contents;
	}

	// saves a file from the server's web address, packed or not, returning false if it has neither
	private async Task<bool> FetchFromWeb( string address, string name )
	{
		try
		{
			on_status( $"downloading {name}" );

			if ( await Request( address + PACKED ) is { } packed )
				cache.Save( name, await GameTask.RunInThreadAsync( () => Bzip2.Decompress( packed, MAX_FILE ) ) );
			else if ( await Request( address ) is { } contents )
				cache.Save( name, contents );
			else
				return false;

			return true;
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not get {address}: {error.Message}" );
			return false;
		}
	}

	// returns a web file, or null if it cannot be had
	private async Task<byte[]> Request( string address )
	{
		try
		{
			if ( new Uri( address ).HostNameType == UriHostNameType.Dns )
				return await Http.RequestBytesAsync( address );

			// only the bridge can reach servers without a name
			return await InTurn( async () =>
			{
				var target = new MemoryStream();
				await bridge.CopyTo( await bridge.Fetch( address, null ), target );
				return target.ToArray();
			} );
		}
		catch ( Exception error )
		{
			Log.Info( $"{address}: {error.Message}" );
			return null;
		}
	}
}

// a file the bridge has ready, and which version of it
public readonly record struct BridgeFile( long Size, uint Version );
