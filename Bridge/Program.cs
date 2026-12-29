using System.Net;

namespace TerrysMod;

public static class Program
{
	// localhost ports the game is allowed to reach, in the order it tries them
	private static readonly int[] PORTS = [8080, 8443];

	// makes the bridge act as if no steam account here had gmod
	private const string ANONYMOUS = "--anonymous";

	private const string TITLE = "Terry's Mod Bridge";
	private const string RUNNING = "terrys-mod-bridge";
	private const string LOG = "log.txt";

	// runs the bridge until its window is closed
	[STAThread]
	public static void Main( string[] words )
	{
		if ( words is [SteamHelper.WORD, var pipe] )
		{
			SteamHelper.Run( pipe );
			return;
		}

		ApplicationConfiguration.Initialize();
		using var running = new Mutex( true, RUNNING, out var is_first );

		if ( !is_first )
		{
			MessageBox.Show( "The bridge is already running. Look for its window in the taskbar.", TITLE );
			return;
		}

		if ( Listen() is not { } listener )
		{
			MessageBox.Show( $"Another program is using ports {string.Join( " and ", PORTS )}, which the bridge needs one of. Close it and open the bridge again.", TITLE );
			return;
		}

		// what went wrong for a player can be read here
		Console.SetOut( new StreamWriter( Path.Combine( Directory.CreateDirectory( Pairing.Folder ).FullName, LOG ) ) { AutoFlush = true } );
		var window = new BridgeWindow();
		_ = Task.Run( () => Serve( listener, window, words.Contains( ANONYMOUS ) ) );
		Application.Run( window );
	}

	// returns a listener on the first free allowed port, or null if there is none
	private static HttpListener Listen()
	{
		foreach ( var port in PORTS )
		{
			var listener = new HttpListener();
			listener.Prefixes.Add( $"http://localhost:{port}/" );

			try
			{
				listener.Start();
				return listener;
			}
			catch ( HttpListenerException )
			{
				listener.Close();
			}
		}

		return null;
	}

	// takes in every connection for as long as the bridge runs
	private static async Task Serve( HttpListener listener, BridgeWindow window, bool is_anonymous )
	{
		var pairing = Pairing.Load();
		var hosted = new HostedServer();

		while ( true )
		{
			var context = await listener.GetContextAsync();
			_ = Handle( context, pairing, hosted, window, is_anonymous );
		}
	}

	// serves one game connection, refusing anything that is not the game
	private static async Task Handle( HttpListenerContext context, Pairing pairing, HostedServer hosted, BridgeWindow window, bool is_anonymous )
	{
		if ( !context.Request.IsWebSocketRequest || !IsFromGame( context.Request ) )
		{
			context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
			context.Response.Close();
			return;
		}

		var is_shown = false;

		try
		{
			var socket = await context.AcceptWebSocketAsync( null );
			using var session = new Session( socket.WebSocket, pairing, hosted, is_anonymous, window.AskPlayer );

			session.OnPaired += () =>
			{
				is_shown = true;
				window.CountGame( 1 );
			};

			await session.Run();
		}
		catch ( Exception error )
		{
			Console.WriteLine( $"session failed: {error.Message}" );
		}

		if ( is_shown )
			window.CountGame( -1 );
	}

	// returns false for web pages, which always send an origin, and for rebound dns names
	private static bool IsFromGame( HttpListenerRequest request )
	{
		return request.Headers["Origin"] is null && request.Url.Host == "localhost";
	}
}
