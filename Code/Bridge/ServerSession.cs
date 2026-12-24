using System;
using System.Threading.Tasks;

// the gmod server being played on, controlled from the console
public static class ServerSession
{
	private const int TICK_MS = 15;

	private static GameClient current;

	// joins a server given as host:port and stays until either side leaves
	[ConCmd( "gmod_connect" )]
	public static async Task Connect( string address, string password = "" )
	{
		Disconnect();
		using var bridge = new BridgeConnection();

		try
		{
			await bridge.Connect( PairingCode.Load() );
			await bridge.Open( address );

			var version = await GetVersion( bridge );
			var ticket = await bridge.GetTicket();
			var client = new GameClient( datagram => _ = bridge.Send( datagram ), ticket, version ) { Password = password };
			client.OnLog += text => Log.Info( text );
			client.OnChat += line => Log.Info( $"{line.Player}: {line.Text}" );
			bridge.OnDatagram += client.Receive;
			current = client;

			while ( client.State != SignonState.None )
			{
				client.Tick( RealTime.Now );
				await GameTask.DelayRealtime( TICK_MS );
			}
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not play on {address}: {error.Message}" );
		}
	}

	// returns the server's game version, assuming ours if the server hides its info
	private static async Task<string> GetVersion( BridgeConnection bridge )
	{
		try
		{
			return (await ServerQuery.GetInfo( bridge )).Version;
		}
		catch ( TimeoutException )
		{
			Log.Info( $"no answer to the info query, joining as {GameClient.GAME_VERSION}" );
			return GameClient.GAME_VERSION;
		}
	}

	// says something in the server's chat
	[ConCmd( "gmod_say" )]
	public static void Say( string text )
	{
		if ( current is { State: SignonState.Full } )
			current.SendCommand( $"say {text}" );
	}

	// leaves the current server
	[ConCmd( "gmod_disconnect" )]
	public static void Disconnect()
	{
		if ( current is not null && current.State != SignonState.None )
			current.Disconnect( "Disconnect by user." );
	}
}
