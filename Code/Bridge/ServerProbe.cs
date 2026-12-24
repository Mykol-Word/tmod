using System;
using System.Threading;
using System.Threading.Tasks;

// console commands that check the path to a gmod server without joining it
public static class ServerProbe
{
	private const string CODE_FILE = "bridge-code.txt";
	private const int TIMEOUT_MS = 3000;

	// saves the pairing code shown in the bridge window
	[ConCmd( "gmod_pair" )]
	public static void Pair( string code )
	{
		FileSystem.Data.WriteAllText( CODE_FILE, code );
		Log.Info( "pairing code saved" );
	}

	// logs a server's info and whether it would accept a join request
	[ConCmd( "gmod_probe" )]
	public static async Task Probe( string address )
	{
		if ( !FileSystem.Data.FileExists( CODE_FILE ) )
		{
			Log.Warning( "run gmod_pair with the code from the bridge window first" );
			return;
		}

		using var bridge = new BridgeConnection();

		try
		{
			await bridge.Connect( FileSystem.Data.ReadAllText( CODE_FILE ) );
			await bridge.Open( address );

			var info = await QueryInfo( bridge );
			Log.Info( $"{info.Name} | {info.Gamemode} on {info.Map} | {info.Players}/{info.MaxPlayers} | {info.Version}" );

			var challenge = await Ask( bridge, Challenge.Request( Random.Shared.Next() ), Challenge.Parse );
			Log.Info( $"join challenge received, auth protocol {challenge.AuthProtocol}, server {challenge.ServerSteamId}" );
		}
		catch ( Exception error )
		{
			Log.Warning( $"probe of {address} failed: {error.Message}" );
		}
	}

	// returns the server's info, repeating the request with a challenge when asked to
	private static async Task<ServerInfo> QueryInfo( BridgeConnection bridge )
	{
		var reply = await Ask( bridge, ServerInfo.Request(), packet => IsInfoReply( packet ) ? packet : null );
		var challenge = Challenge.ParseQuery( reply );

		if ( challenge is null )
			return ServerInfo.Parse( reply );

		return await Ask( bridge, ServerInfo.Request( challenge ), ServerInfo.Parse );
	}

	// returns true for either answer a server can give to an info request
	private static bool IsInfoReply( byte[] packet )
	{
		return Challenge.ParseQuery( packet ) is not null || ServerInfo.Parse( packet ) is not null;
	}

	// sends a packet and returns the first reply the parser accepts, throwing if none comes in time
	private static async Task<T> Ask<T>( BridgeConnection bridge, byte[] packet, Func<byte[], T> parse ) where T : class
	{
		var answer = new TaskCompletionSource<T>();
		using var timeout = new CancellationTokenSource( TIMEOUT_MS );
		using var on_timeout = timeout.Token.Register( () => answer.TrySetException( new TimeoutException( "the server did not answer" ) ) );

		void Check( byte[] reply )
		{
			if ( parse( reply ) is { } parsed )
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
}
