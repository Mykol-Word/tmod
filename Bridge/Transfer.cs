using System.Net;

namespace TerrysMod;

// one file on its way to the game, which reads it in pieces
public sealed class Transfer : IDisposable
{
	private const int MAX_CHUNK = 1024 * 1024;
	private const string WORKSHOP = "workshop/";
	private const string INSTALLED = "installed/";
	private const string OWN = "gmod/";

	private readonly Stream file;
	private readonly Action discard;

	public uint Version { get; private init; }
	public long Size => file.Length;

	private Transfer( Stream file, Action discard = null )
	{
		this.file = file;
		this.discard = discard;
	}

	// fetches workshop/ and an addon's number and version with those of the next ones after it, which is empty if the game has the newest, installed/ and a map or package of the server or gmod installed here, gmod/ and a package or list of phrases of the installed gmod, or a web address, throwing if it cannot be had
	public static async Task<Transfer> Start( string source, Func<SteamUser> steam, IPAddress server, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		if ( source.StartsWith( WORKSHOP ) )
		{
			var wanted = source[WORKSHOP.Length..].Split( ',' ).Select( ReadAddon ).ToList();
			var (path, version, discard) = await Workshop.Download( wanted, steam, on_progress, stop );
			var contents = path is null ? Stream.Null : new FileStream( path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete );
			return new Transfer( contents, discard ) { Version = version };
		}

		if ( source.StartsWith( INSTALLED ) )
			return new Transfer( new FileStream( InstalledFiles.Find( source[INSTALLED.Length..], steam ), FileMode.Open, FileAccess.Read, FileShare.Read ) );

		if ( source.StartsWith( OWN ) )
			return new Transfer( new FileStream( InstalledFiles.FindOwn( source[OWN.Length..], steam ), FileMode.Open, FileAccess.Read, FileShare.Read ) );

		var target = new FileStream( Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose );

		try
		{
			await WebDownload.Download( source, server, target, on_progress, stop );
			return new Transfer( target );
		}
		catch
		{
			target.Dispose();
			throw;
		}
	}

	// returns the next piece from a place in the file, or nothing at its end
	public byte[] Read( long offset, int length = MAX_CHUNK )
	{
		if ( offset < 0 || offset > Size || length < 0 )
			return [];

		var chunk = new byte[Math.Min( Math.Min( MAX_CHUNK, length ), Size - offset )];
		file.Position = offset;
		file.ReadExactly( chunk );
		return chunk;
	}

	// deletes the file if it was only here for the game, which has all of it now
	public void Discard()
	{
		file.Dispose();
		discard?.Invoke();
	}

	public void Dispose()
	{
		file.Dispose();
	}

	// reads an addon's number and the version of it the game has, or 0
	private static (ulong Id, uint Version) ReadAddon( string text )
	{
		var parts = text.Split( ':' );
		return (ulong.Parse( parts[0] ), uint.Parse( parts[1] ));
	}
}
