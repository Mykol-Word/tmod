using System;
using System.Threading.Tasks;

// console command that checks the path to a gmod server without joining it
public static class ServerProbe
{
	// logs a server's info and whether it would accept a join request
	[ConCmd( "gmod_probe" )]
	public static async Task Probe( string address )
	{
		using var bridge = new BridgeConnection();

		try
		{
			await bridge.Connect( PairingCode.Load() );
			await bridge.Open( address );

			var info = await ServerQuery.GetInfo( bridge );
			Log.Info( $"{info.Name} | {info.Gamemode} on {info.Map} | {info.Players}/{info.MaxPlayers} | {info.Version}" );

			var challenge = await ServerQuery.Ask( bridge, Challenge.Request( Random.Shared.Next() ), Challenge.Parse );
			Log.Info( $"join challenge received, auth protocol {challenge.AuthProtocol}, server {challenge.ServerSteamId}" );
		}
		catch ( Exception error )
		{
			Log.Warning( $"probe of {address} failed: {error.Message}" );
		}
	}
}
