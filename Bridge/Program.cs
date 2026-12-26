using System.Net;

namespace TerrysMod;

public static class Program
{
	// localhost ports the game is allowed to reach, in the order it tries them
	private static readonly int[] PORTS = [8080, 8443];

	// makes the bridge act as if no steam account here had gmod
	private const string ANONYMOUS = "--anonymous";

	// runs the bridge until the window is closed
	public static async Task Main( string[] words )
	{
		if ( words is [SteamHelper.WORD, var pipe] )
		{
			SteamHelper.Run( pipe );
			return;
		}

		var listener = Listen( out var port );
		var pairing = Pairing.Load();
		var hosted = new HostedServer();

		Console.WriteLine( $"terry's mod bridge, listening on localhost:{port}" );
		Console.WriteLine( $"pairing code: {pairing.Code}" );

		while ( true )
		{
			var context = await listener.GetContextAsync();
			_ = Handle( context, pairing, hosted, words.Contains( ANONYMOUS ) );
		}
	}

	// returns a listener on the first free allowed port
	private static HttpListener Listen( out int port )
	{
		foreach ( var candidate in PORTS )
		{
			var listener = new HttpListener();
			listener.Prefixes.Add( $"http://localhost:{candidate}/" );

			try
			{
				listener.Start();
				port = candidate;
				return listener;
			}
			catch ( HttpListenerException )
			{
				Console.WriteLine( $"port {candidate} is in use" );
			}
		}

		throw new InvalidOperationException( "no usable port, close whatever is using 8080 or 8443" );
	}

	// serves one game connection, refusing anything that is not the game
	private static async Task Handle( HttpListenerContext context, Pairing pairing, HostedServer hosted, bool is_anonymous )
	{
		if ( !context.Request.IsWebSocketRequest || !IsFromGame( context.Request ) )
		{
			context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
			context.Response.Close();
			return;
		}

		try
		{
			var socket = await context.AcceptWebSocketAsync( null );
			using var session = new Session( socket.WebSocket, pairing, hosted, is_anonymous );
			await session.Run();
		}
		catch ( Exception error )
		{
			Console.WriteLine( $"session failed: {error.Message}" );
		}
	}

	// returns false for web pages, which always send an origin, and for rebound dns names
	private static bool IsFromGame( HttpListenerRequest request )
	{
		return request.Headers["Origin"] is null && request.Url.Host == "localhost";
	}
}
