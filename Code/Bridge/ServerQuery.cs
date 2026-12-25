using System;
using System.Threading;
using System.Threading.Tasks;

// asks a server questions that need no connection
public static class ServerQuery
{
	private const int TIMEOUT_MS = 3000;

	// returns the server's info, repeating the request with a challenge when asked to
	public static async Task<ServerInfo> GetInfo( BridgeConnection bridge )
	{
		var reply = await Ask( bridge, ServerInfo.Request(), packet => IsInfoReply( packet ) ? packet : null );
		var challenge = Challenge.ParseQuery( reply );

		if ( challenge is null )
			return ServerInfo.Parse( reply );

		return await Ask( bridge, ServerInfo.Request( challenge ), ServerInfo.Parse );
	}

	// returns who is on the server, throwing if it does not say
	public static async Task<List<ServerPlayer>> GetPlayers( BridgeConnection bridge )
	{
		var reply = await Ask( bridge, ServerPlayer.Request(), packet => Challenge.ParseQuery( packet ) is not null || ServerPlayer.Parse( packet ) is not null ? packet : null );
		return Challenge.ParseQuery( reply ) is { } challenge ? await Ask( bridge, ServerPlayer.Request( challenge ), ServerPlayer.Parse ) : ServerPlayer.Parse( reply );
	}

	// sends a packet and returns the first reply the parser accepts, throwing if none comes in time
	public static async Task<T> Ask<T>( BridgeConnection bridge, byte[] packet, Func<byte[], T> parse ) where T : class
	{
		var answer = new TaskCompletionSource<T>();
		var assembler = new PacketAssembler();
		using var timeout = new CancellationTokenSource( TIMEOUT_MS );
		using var on_timeout = timeout.Token.Register( () => answer.TrySetException( new TimeoutException( "the server did not answer" ) ) );

		void Check( byte[] reply )
		{
			if ( assembler.Receive( reply ) is { } whole && parse( whole ) is { } parsed )
				answer.TrySetResult( parsed );
		}

		bridge.OnDatagram += Check;

		try
		{
			await bridge.Send( packet );
			return await answer.Task;
		}
		finally
		{
			bridge.OnDatagram -= Check;
		}
	}

	// returns true for either answer a server can give to an info request
	private static bool IsInfoReply( byte[] packet )
	{
		return Challenge.ParseQuery( packet ) is not null || ServerInfo.Parse( packet ) is not null;
	}
}
