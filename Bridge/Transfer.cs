using System.Net;

namespace TerrysMod;

// one file on its way to the game, which reads it in pieces
public sealed class Transfer : IDisposable
{
	private const int MAX_CHUNK = 1024 * 1024;
	private const string WORKSHOP = "workshop/";
	private const string INSTALLED = "installed/";

	private readonly FileStream file;

	public uint Version { get; private init; }
	public long Size => file.Length;

	private Transfer( FileStream file )
	{
		this.file = file;
	}

	// fetches workshop/ and an addon's number with those of the next ones after it, installed/ and a map or package of the gmod or server installed here, or a web address, throwing if it cannot be had
	public static async Task<Transfer> Start( string source, Func<SteamUser> steam, IPAddress server, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		if ( source.StartsWith( WORKSHOP ) )
		{
			var ids = source[WORKSHOP.Length..].Split( ',' ).Select( ulong.Parse ).ToArray();
			var (path, version) = await Workshop.Download( ids[0], ids[1..], steam, on_progress, stop );
			return new Transfer( new FileStream( path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete ) ) { Version = version };
		}

		if ( source.StartsWith( INSTALLED ) )
			return new Transfer( new FileStream( InstalledFiles.Find( source[INSTALLED.Length..], steam ), FileMode.Open, FileAccess.Read, FileShare.Read ) );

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
	public byte[] Read( long offset )
	{
		if ( offset < 0 || offset > Size )
			return [];

		var chunk = new byte[Math.Min( MAX_CHUNK, Size - offset )];
		file.Position = offset;
		file.ReadExactly( chunk );
		return chunk;
	}

	public void Dispose()
	{
		file.Dispose();
	}
}
