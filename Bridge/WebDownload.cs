using System.Net;

namespace TerrysMod;

// files from web servers given as an ip address, which the game itself may not reach
public static class WebDownload
{
	private const long MAX_SIZE = 1024L * 1024 * 1024;
	private const int REPORT_BYTES = 1024 * 1024;

	private static readonly HttpClient client = new( new HttpClientHandler { AllowAutoRedirect = false } );

	// saves a file, throwing if it cannot be had or its address is on a private network the game server is not on
	public static async Task Download( string address, IPAddress server, Stream target, Action<ulong, ulong> on_progress, CancellationToken stop )
	{
		if ( !Uri.TryCreate( address, UriKind.Absolute, out var uri ) || uri.Scheme is not ("http" or "https") || !IPAddress.TryParse( uri.DnsSafeHost, out var host ) )
			throw new InvalidOperationException( $"{address} is not a web address with an ip" );

		if ( !host.Equals( server ) && !IsPublic( host ) )
			throw new InvalidOperationException( $"{host} is on a private network" );

		using var response = await client.GetAsync( uri, HttpCompletionOption.ResponseHeadersRead, stop );

		if ( response.StatusCode != HttpStatusCode.OK )
			throw new InvalidOperationException( $"{address} answered {(int)response.StatusCode}" );

		var total = response.Content.Headers.ContentLength ?? 0;
		using var source = await response.Content.ReadAsStreamAsync( stop );
		var buffer = new byte[REPORT_BYTES];

		while ( true )
		{
			var length = await source.ReadAtLeastAsync( buffer, buffer.Length, false, stop );

			if ( length == 0 )
				return;

			if ( target.Length + length > MAX_SIZE )
				throw new InvalidOperationException( $"{address} is too large" );

			await target.WriteAsync( buffer.AsMemory( 0, length ), stop );
			on_progress( (ulong)target.Length, (ulong)total );
		}
	}

	// returns false for this machine, home networks and addresses with a special meaning
	private static bool IsPublic( IPAddress address )
	{
		if ( address.IsIPv4MappedToIPv6 )
			address = address.MapToIPv4();

		if ( IPAddress.IsLoopback( address ) )
			return false;

		var part = address.GetAddressBytes();

		// global ipv6 addresses all start with 2 or 3
		if ( part.Length > 4 )
			return part[0] >> 4 is 2 or 3;

		return part[0] switch
		{
			0 or 10 or >= 224 => false,
			100 => part[1] is < 64 or > 127,
			169 => part[1] != 254,
			172 => part[1] is < 16 or > 31,
			192 => part[1] != 168 && (part[1] != 0 || part[2] is not (0 or 2)),
			198 => part[1] is not (18 or 19),
			_ => true
		};
	}
}
