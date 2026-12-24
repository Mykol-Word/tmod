using System;
using System.Text;
using System.Threading.Tasks;

// the game's end of the bridge, carrying datagrams to and from one gmod server
public sealed class BridgeConnection : IDisposable
{
	private static readonly int[] PORTS = { 8080, 8443 };

	private WebSocket socket;
	private TaskCompletionSource<byte[]> reply;

	public event Action<byte[]> OnDatagram;

	// connects to a running bridge and pairs with it, throwing if either fails
	public async Task Connect( string pairing_code )
	{
		await ConnectSocket();
		await Request( BridgeFrame.Hello, pairing_code );
	}

	// points the bridge at a server given as host:port, throwing if it cannot be reached
	public Task Open( string address )
	{
		return Request( BridgeFrame.Open, address );
	}

	// returns a fresh steam ticket for gmod, throwing if steam will not issue one
	public async Task<SteamTicket> GetTicket()
	{
		var payload = await Request( BridgeFrame.Ticket, "" );
		return new SteamTicket( BitConverter.ToUInt64( payload ), payload.AsSpan( sizeof( ulong ) ).ToArray() );
	}

	// sends one raw datagram to the open server, which is lost if the bridge is gone
	public ValueTask Send( byte[] datagram )
	{
		return socket.IsConnected ? SendFrame( BridgeFrame.Datagram, datagram ) : ValueTask.CompletedTask;
	}

	// closes the bridge connection, which also drops the server
	public void Dispose()
	{
		socket?.Dispose();
	}

	// opens a socket on the first port a bridge answers on
	private async Task ConnectSocket()
	{
		foreach ( var port in PORTS )
		{
			var candidate = new WebSocket( 128 * 1024 );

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
			candidate.OnDisconnected += ( status, reason ) => reply?.TrySetException( new InvalidOperationException( $"bridge disconnected: {reason}" ) );
			socket = candidate;
			return;
		}

		throw new InvalidOperationException( "the bridge is not running" );
	}

	// sends a text frame and returns what the bridge answers
	private async Task<byte[]> Request( BridgeFrame frame, string payload )
	{
		reply = new TaskCompletionSource<byte[]>();
		await SendFrame( frame, Encoding.UTF8.GetBytes( payload ) );
		return await reply.Task;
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
			reply.TrySetException( new InvalidOperationException( Encoding.UTF8.GetString( payload ) ) );
		else
			reply.TrySetResult( payload );
	}
}
