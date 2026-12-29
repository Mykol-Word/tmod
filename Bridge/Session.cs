using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace TerrysMod;

// one game connection relaying to at most one server
public sealed class Session : IDisposable
{
	private const int MAX_FRAME = 64 * 1024;
	private const int STOP_MS = 1000;
	private const int VOICE_MS = 40;
	private const int SERVERS_MS = 50;
	private const int VOICE_RATE_SIZE = sizeof( ushort );

	// servers on this machine ignore datagrams from 127.0.0.1
	private static readonly IPAddress LOCAL_SOURCE = IPAddress.Parse( "127.0.0.5" );

	private readonly WebSocket game;
	private readonly Pairing pairing;
	private readonly HostedServer hosted;
	private readonly SemaphoreSlim send_lock = new( 1 );
	private readonly CancellationTokenSource lifetime = new();
	private Socket server;
	private SteamUser steam;
	private Transfer transfer;
	private Task fetching = Task.CompletedTask;
	private Task listing = Task.CompletedTask;
	private Task recording = Task.CompletedTask;
	private bool is_voice_missing;
	private bool paired;

	private readonly Func<Task<bool>> ask_player;

	// raised once the game has shown that the player allowed it
	public event Action OnPaired;

	// true to act as if no steam account here had gmod
	private readonly bool is_anonymous;

	public Session( WebSocket game, Pairing pairing, HostedServer hosted, bool is_anonymous, Func<Task<bool>> ask_player )
	{
		this.ask_player = ask_player;
		this.is_anonymous = is_anonymous;
		this.game = game;
		this.pairing = pairing;
		this.hosted = hosted;
	}

	// relays until the game disconnects or breaks the protocol
	public async Task Run()
	{
		var buffer = new byte[MAX_FRAME];

		while ( true )
		{
			var length = await Receive( buffer );

			if ( length == 0 )
				return;

			var frame = (BridgeFrame)buffer[0];
			var payload = buffer.AsMemory( 1, length - 1 );

			if ( !paired && frame is not (BridgeFrame.Hello or BridgeFrame.Pair) )
			{
				await Fail( "not paired" );
				return;
			}

			switch ( frame )
			{
				case BridgeFrame.Hello:
					if ( !pairing.Matches( payload.Span ) )
					{
						await Task.Delay( 1000 );
						await Fail( "wrong pairing code" );
						return;
					}

					if ( !paired )
					{
						hosted.Enter();
						OnPaired?.Invoke();
					}

					paired = true;
					await Send( BridgeFrame.Hello, (byte[])[BridgeVersion.CURRENT] );
					break;

				case BridgeFrame.Pair:
					if ( !await ask_player() )
					{
						await Fail( "the bridge was told not to allow this game" );
						return;
					}

					await Send( BridgeFrame.Pair, Encoding.UTF8.GetBytes( pairing.Code ) );
					break;

				case BridgeFrame.Open:
					await Open( Encoding.UTF8.GetString( payload.Span ) );
					break;

				case BridgeFrame.Ticket:
					await SendTicket();
					break;

				case BridgeFrame.Fetch when fetching.IsCompleted:
					fetching = Fetch( Encoding.UTF8.GetString( payload.Span ) );
					break;

				case BridgeFrame.Servers when listing.IsCompleted:
					listing = ListServers( Encoding.UTF8.GetString( payload.Span ) );
					break;

				case BridgeFrame.Voice when payload.Length > 0:
					await HandleVoice( payload.ToArray() );
					break;

				case BridgeFrame.Host when payload.Length > 0:
					await HandleHost( payload );
					break;

				case BridgeFrame.Chunk when transfer is not null && payload.Length == sizeof( long ):
					await Send( BridgeFrame.Chunk, transfer.Read( BitConverter.ToInt64( payload.Span ) ) );
					break;

				case BridgeFrame.Chunk when transfer is not null && payload.Length == sizeof( long ) + sizeof( int ):
					await Send( BridgeFrame.Chunk, transfer.Read( BitConverter.ToInt64( payload.Span ), BitConverter.ToInt32( payload.Span[sizeof( long )..] ) ) );
					break;

				case BridgeFrame.Stored when transfer is not null && fetching.IsCompleted:
					Discard();
					break;

				case BridgeFrame.Datagram when server is not null:
					await server.SendAsync( payload );
					break;

				case BridgeFrame.Close:
					await game.CloseOutputAsync( WebSocketCloseStatus.NormalClosure, "goodbye", lifetime.Token );
					return;

				default:
					await Fail( $"unexpected frame {frame}" );
					return;
			}
		}
	}

	// closes both sides of the relay
	public void Dispose()
	{
		lifetime.Cancel();

		if ( paired )
			_ = hosted.Leave();

		// a list still being read needs steam until it has stopped
		Task.WaitAny( [Task.WhenAll( listing, recording )], STOP_MS );
		server?.Dispose();
		transfer?.Dispose();
		steam?.Dispose();
		game.Dispose();
	}

	// connects to a server given as host:port and starts relaying its replies
	private async Task Open( string address )
	{
		if ( server is not null )
		{
			await Fail( "already open" );
			return;
		}

		var split = address.LastIndexOf( ':' );

		if ( split < 1 || !ushort.TryParse( address[(split + 1)..], out var port ) )
		{
			await Fail( $"bad address {address}" );
			return;
		}

		try
		{
			var hosts = await Dns.GetHostAddressesAsync( address[..split], AddressFamily.InterNetwork );
			var socket = new Socket( AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp );

			if ( IPAddress.IsLoopback( hosts[0] ) )
				socket.Bind( new IPEndPoint( LOCAL_SOURCE, 0 ) );

			await socket.ConnectAsync( hosts[0], port );
			server = socket;
		}
		catch ( SocketException error )
		{
			await Fail( $"cannot reach {address}: {error.Message}" );
			return;
		}

		Console.WriteLine( $"relaying to {address}" );
		await Send( BridgeFrame.Open, default );
		_ = RelayReplies();
	}

	// sends the game a steam ticket for the signed in player, or nothing if they have no gmod, which few servers accept
	private async Task SendTicket()
	{
		byte[] ticket;

		try
		{
			ticket = GetSteam().CreateTicket();
		}
		catch ( InvalidOperationException error )
		{
			Console.WriteLine( $"joining without a ticket: {error.Message}" );
			ticket = [];
		}

		await Send( BridgeFrame.Ticket, ticket );
	}

	// returns the signed in account, throwing if there is none that owns gmod
	private SteamUser GetSteam()
	{
		return is_anonymous ? throw new InvalidOperationException( "running without an account" ) : steam ??= new SteamUser();
	}

	// gets a file ready and tells the game its size and version, or why it cannot be had
	private async Task Fetch( string source )
	{
		transfer?.Dispose();
		transfer = null;

		try
		{
			transfer = await Transfer.Start( source, GetSteam, (server?.RemoteEndPoint as IPEndPoint)?.Address, ReportProgress, lifetime.Token );
			await Send( BridgeFrame.Fetch, (byte[])[1, .. BitConverter.GetBytes( transfer.Size ), .. BitConverter.GetBytes( transfer.Version )] );
		}
		catch ( Exception error ) when ( !lifetime.IsCancellationRequested )
		{
			Console.WriteLine( $"{source}: {error.Message}" );
			await Send( BridgeFrame.Fetch, (byte[])[0, .. Encoding.UTF8.GetBytes( error.Message )] );
		}
	}

	// lets go of the file the game has stored, deleting it if nothing else needs it
	private void Discard()
	{
		try
		{
			transfer.Discard();
		}
		catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException or InvalidOperationException )
		{
			Console.WriteLine( $"could not delete a copy: {error.Message}" );
		}

		transfer = null;
	}

	// passes on one of steam's lists of servers as they answer, then why there are no more, which is empty if that was all
	private async Task ListServers( string kind )
	{
		var reason = "";

		try
		{
			var steam = GetSteam();
			steam.StartServerList( kind );

			while ( steam.TakeServers() is { } servers )
			{
				if ( servers.Length > 0 )
					await Send( BridgeFrame.Servers, (byte[])[1, .. servers] );
				else
					await Task.Delay( SERVERS_MS, lifetime.Token );
			}
		}
		catch ( Exception error ) when ( !lifetime.IsCancellationRequested )
		{
			Console.WriteLine( $"no {kind} servers: {error.Message}" );
			reason = error.Message;
		}

		await Send( BridgeFrame.Servers, (byte[])[0, .. Encoding.UTF8.GetBytes( reason )] );
	}

	// does what the game asks of the player's own server and tells how it is doing
	private async Task HandleHost( ReadOnlyMemory<byte> payload )
	{
		var problem = "";

		try
		{
			switch ( (HostFrame)payload.Span[0] )
			{
				case HostFrame.Install:
					hosted.Install();
					break;
				case HostFrame.Start:
					hosted.Start( JsonSerializer.Deserialize<HostSettings>( payload.Span[1..] ) );
					break;
				case HostFrame.Stop:
					hosted.Stop();
					break;
			}
		}
		catch ( Exception error )
		{
			Console.WriteLine( $"no server: {error.Message}" );
			problem = error.Message;
		}

		var status = hosted.GetStatus();
		await Send( BridgeFrame.Host, JsonSerializer.SerializeToUtf8Bytes( problem.Length > 0 ? status with { Problem = problem } : status ) );
	}

	// turns the microphone on or off, or turns what someone said into sound; the byte after the type says whose it is
	private async Task HandleVoice( byte[] payload )
	{
		if ( is_voice_missing )
			return;

		try
		{
			var steam = GetSteam();

			switch ( (VoiceFrame)payload[0] )
			{
				case VoiceFrame.Stop:
					steam.RecordVoice( false );
					break;
				case VoiceFrame.Record:
					steam.RecordVoice( true );

					if ( recording.IsCompleted )
						recording = RelayVoice( steam );

					break;
				case VoiceFrame.Decode when payload.Length > 1 + VOICE_RATE_SIZE + 1:
					var rate = BitConverter.ToUInt16( payload, 1 );
					await Send( BridgeFrame.Voice, (byte[])[(byte)VoiceFrame.Decode, payload[3], .. steam.DecodeVoice( payload[4..], rate )] );
					break;
			}
		}
		catch ( InvalidOperationException error )
		{
			is_voice_missing = true;
			Console.WriteLine( $"no voice chat: {error.Message}" );
		}
	}

	// passes on what the player says until the microphone is off
	private async Task RelayVoice( SteamUser steam )
	{
		try
		{
			while ( steam.ReadVoice() is { } data )
			{
				if ( data.Length > 0 )
					await Send( BridgeFrame.Voice, (byte[])[(byte)VoiceFrame.Record, .. data] );

				await Task.Delay( VOICE_MS, lifetime.Token );
			}
		}
		catch ( Exception error ) when ( error is OperationCanceledException or WebSocketException )
		{
			steam.RecordVoice( false );
		}
	}

	// tells the game how much of a file is here
	private void ReportProgress( ulong received, ulong total )
	{
		_ = Send( BridgeFrame.Progress, (byte[])[.. BitConverter.GetBytes( received ), .. BitConverter.GetBytes( total )] );
	}

	// passes every datagram from the server to the game
	private async Task RelayReplies()
	{
		var buffer = new byte[MAX_FRAME];

		while ( !lifetime.IsCancellationRequested )
		{
			try
			{
				var length = await server.ReceiveAsync( buffer, lifetime.Token );
				await Send( BridgeFrame.Datagram, buffer.AsMemory( 0, length ) );
			}
			catch ( SocketException error ) when ( error.SocketErrorCode == SocketError.ConnectionReset )
			{
				// windows reports an unreachable port this way, the server may still come up
			}
			catch ( Exception error ) when ( error is OperationCanceledException or ObjectDisposedException or WebSocketException )
			{
				return;
			}
		}
	}

	// returns the length of the next whole frame, or zero once the game has closed
	private async Task<int> Receive( byte[] buffer )
	{
		var length = 0;

		while ( true )
		{
			if ( length == buffer.Length )
				throw new InvalidDataException( "frame too large" );

			ValueWebSocketReceiveResult result;

			try
			{
				result = await game.ReceiveAsync( buffer.AsMemory( length ), lifetime.Token );
			}
			catch ( WebSocketException error ) when ( error.WebSocketErrorCode == WebSocketError.ConnectionClosedPrematurely )
			{
				// s&box drops the connection without a closing handshake
				return 0;
			}

			if ( result.MessageType == WebSocketMessageType.Close )
				return 0;

			length += result.Count;

			if ( result.EndOfMessage )
				return length;
		}
	}

	// tells the game why something was refused
	private Task Fail( string reason )
	{
		Console.WriteLine( reason );
		return Send( BridgeFrame.Error, Encoding.UTF8.GetBytes( reason ) );
	}

	// sends one frame to the game
	private async Task Send( BridgeFrame frame, ReadOnlyMemory<byte> payload )
	{
		var message = new byte[payload.Length + 1];
		message[0] = (byte)frame;
		payload.CopyTo( message.AsMemory( 1 ) );

		await send_lock.WaitAsync( lifetime.Token );

		try
		{
			await game.SendAsync( message, WebSocketMessageType.Binary, true, lifetime.Token );
		}
		finally
		{
			send_lock.Release();
		}
	}
}
