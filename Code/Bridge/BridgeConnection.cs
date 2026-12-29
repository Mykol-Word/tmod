using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

// the game's end of the bridge, carrying datagrams to and from one gmod server
public sealed class BridgeConnection : IDisposable
{
	private static readonly int[] PORTS = { 8080, 8443 };

	private WebSocket socket;
	private const int MAX_FRAME = 2 * 1024 * 1024;

	private readonly Dictionary<BridgeFrame, TaskCompletionSource<byte[]>> replies = new();
	private Action<float> on_progress;
	private Action<byte[]> on_servers;
	private bool is_closed;

	public event Action<byte[]> OnDatagram;

	// raised with what the player says, ready to send to a server
	public event Action<byte[]> OnRecorded;

	// raised with the samples of what someone said and the number it was given
	public event Action<byte, byte[]> OnDecoded;

	// false once the bridge is gone, which nothing comes back from
	public bool IsConnected => socket.IsConnected;

	// true if the bridge is from before what this game needs
	public bool IsOutdated { get; private set; }

	// connects to a running bridge and pairs with it, throwing if either fails
	public async Task Connect( string pairing_code )
	{
		await ConnectSocket();
		await Pair( pairing_code );
	}

	// shows the bridge that the player allowed this game, throwing if the code is not its own
	public async Task Pair( string pairing_code )
	{
		var version = await Request( BridgeFrame.Hello, pairing_code );
		IsOutdated = version.Length == 0 || version[0] < BridgeVersion.CURRENT;
	}

	// returns the pairing code once the player allows it in the bridge's window, throwing if they do not
	public async Task<string> AskForCode()
	{
		return Encoding.UTF8.GetString( await Request( BridgeFrame.Pair, "" ) );
	}

	// points the bridge at a server given as host:port, throwing if it cannot be reached
	public Task Open( string address )
	{
		return Request( BridgeFrame.Open, address );
	}

	// returns a fresh steam ticket for gmod, or only the player's id if their account has no gmod, which few servers accept
	public async Task<SteamTicket> GetTicket()
	{
		var payload = await Request( BridgeFrame.Ticket, "" );
		return payload.Length == 0 ? new SteamTicket( (ulong)Game.SteamId.Value, [] ) : new SteamTicket( BitConverter.ToUInt64( payload ), payload.AsSpan( sizeof( ulong ) ).ToArray() );
	}

	// has the bridge get a file, throwing if it cannot; only one can be ready at a time
	public async Task<BridgeFile> Fetch( string source, Action<float> on_progress )
	{
		this.on_progress = on_progress;
		var answer = await Request( BridgeFrame.Fetch, source );

		if ( answer[0] == 0 )
			throw new InvalidOperationException( Encoding.UTF8.GetString( answer.AsSpan( 1 ) ) );

		return new BridgeFile( BitConverter.ToInt64( answer, 1 ), BitConverter.ToUInt32( answer, 1 + sizeof( long ) ) );
	}

	// tells the bridge that the game has all of the file it has ready, so that it need not keep a copy
	public void ConfirmStored()
	{
		_ = SendFrame( BridgeFrame.Stored, Array.Empty<byte>() );
	}

	// writes the file the bridge has ready to a stream
	public async Task CopyTo( BridgeFile file, Stream target )
	{
		for ( var offset = 0L; offset < file.Size; )
		{
			var chunk = await Read( offset );

			if ( chunk.Length == 0 )
				throw new InvalidOperationException( "the bridge lost the file" );

			target.Write( chunk );
			offset += chunk.Length;
		}
	}

	// returns a piece of the file the bridge has ready from a place in it, or nothing at its end
	public Task<byte[]> Read( long offset )
	{
		return Request( BridgeFrame.Chunk, BitConverter.GetBytes( offset ) );
	}

	// returns a piece that is no longer than wanted
	public Task<byte[]> Read( long offset, int length )
	{
		return Request( BridgeFrame.Chunk, [.. BitConverter.GetBytes( offset ), .. BitConverter.GetBytes( length )] );
	}

	// returns how the player's own server is doing after asking something of it, which settings are for if it is to start
	public async Task<HostStatus> AskHost( HostFrame frame, HostSettings settings = null )
	{
		var answer = await Request( BridgeFrame.Host, [(byte)frame, .. settings is null ? [] : JsonSerializer.SerializeToUtf8Bytes( settings )] );
		return JsonSerializer.Deserialize<HostStatus>( answer );
	}

	// stops the player's own server without waiting for it
	public void StopHost()
	{
		if ( socket is { IsConnected: true } )
			_ = SendFrame( BridgeFrame.Host, [(byte)HostFrame.Stop] );
	}

	// reads one of steam's lists of gmod servers, handing over what steam knows of them as they answer
	public async Task ReadServers( string kind, Action<byte[]> on_servers )
	{
		this.on_servers = on_servers;
		var answer = await Request( BridgeFrame.Servers, kind );

		if ( answer.Length > 1 )
			throw new InvalidOperationException( Encoding.UTF8.GetString( answer.AsSpan( 1 ) ) );
	}

	// turns the player's microphone on or off
	public void Record( bool is_on )
	{
		SendVoice( [(byte)(is_on ? VoiceFrame.Record : VoiceFrame.Stop)] );
	}

	// asks for the samples of what someone said, which are raised later with the number given
	public void Decode( byte number, byte[] data, int rate )
	{
		SendVoice( [(byte)VoiceFrame.Decode, .. BitConverter.GetBytes( (ushort)rate ), number, .. data] );
	}

	private void SendVoice( byte[] payload )
	{
		if ( socket.IsConnected )
			_ = SendFrame( BridgeFrame.Voice, payload );
	}

	// sends one raw datagram to the open server, which is lost if the bridge is gone
	public ValueTask Send( byte[] datagram )
	{
		return socket.IsConnected ? SendFrame( BridgeFrame.Datagram, datagram ) : ValueTask.CompletedTask;
	}

	// has the bridge hang up once it has passed on everything sent so far
	public void Dispose()
	{
		OnDatagram = null;

		if ( is_closed )
			return;

		is_closed = true;

		if ( socket is { IsConnected: true } )
			_ = SendFrame( BridgeFrame.Close, Array.Empty<byte>() );
		else
			socket?.Dispose();
	}

	// opens a socket on the first port a bridge answers on, throwing if there is none
	public async Task ConnectSocket()
	{
		foreach ( var port in PORTS )
		{
			var candidate = new WebSocket( MAX_FRAME );

			try
			{
				await candidate.Connect( $"ws://localhost:{port}/" );
			}
			catch ( Exception )
			{
				candidate.Dispose();
				continue;
			}

			candidate.OnDataReceived += Receive;
			candidate.OnDisconnected += ( status, reason ) => Fail( $"bridge disconnected: {reason}" );
			socket = candidate;
			return;
		}

		throw new InvalidOperationException( "the bridge is not running" );
	}

	// sends a text frame and returns what the bridge answers
	private Task<byte[]> Request( BridgeFrame frame, string payload )
	{
		return Request( frame, Encoding.UTF8.GetBytes( payload ) );
	}

	private async Task<byte[]> Request( BridgeFrame frame, byte[] payload )
	{
		var reply = new TaskCompletionSource<byte[]>();
		replies[frame] = reply;
		await SendFrame( frame, payload );
		return await reply.Task;
	}

	// ends everything still waiting for an answer
	private void Fail( string reason )
	{
		foreach ( var reply in replies.Values )
		{
			reply.TrySetException( new InvalidOperationException( reason ) );
		}
	}

	// sends one frame to the bridge
	private ValueTask SendFrame( BridgeFrame frame, byte[] payload )
	{
		var message = new byte[payload.Length + 1];
		message[0] = (byte)frame;
		payload.CopyTo( message, 1 );
		return socket.Send( message );
	}

	// routes one frame from the bridge
	private void Receive( Span<byte> message )
	{
		var frame = (BridgeFrame)message[0];
		var payload = message.Slice( 1 ).ToArray();

		if ( frame == BridgeFrame.Datagram )
			OnDatagram?.Invoke( payload );
		else if ( frame == BridgeFrame.Error )
			Fail( Encoding.UTF8.GetString( payload ) );
		else if ( frame == BridgeFrame.Progress )
			on_progress?.Invoke( BitConverter.ToUInt64( payload ) / MathF.Max( 1, BitConverter.ToUInt64( payload, sizeof( ulong ) ) ) );
		else if ( frame == BridgeFrame.Servers && payload[0] == 1 )
			on_servers?.Invoke( payload[1..] );
		else if ( frame == BridgeFrame.Voice && payload[0] == (byte)VoiceFrame.Record )
			OnRecorded?.Invoke( payload[1..] );
		else if ( frame == BridgeFrame.Voice )
			OnDecoded?.Invoke( payload[1], payload[2..] );
		else if ( replies.TryGetValue( frame, out var reply ) )
			reply.TrySetResult( payload );
	}
}
