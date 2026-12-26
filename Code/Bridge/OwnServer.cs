using System;
using System.Threading.Tasks;

// the gmod server the player can start from the menu, which the bridge installs and runs
public static class OwnServer
{
	private const string CHOICES = "gmod/host.json";
	private const string FAVORITES = "gmod/maps.json";

	// servers with many addons download them before they answer
	private const int MAX_START_SECONDS = 600;

	// returns what the last server was started with, or null if there was none
	public static HostSettings LoadChoices()
	{
		return FileSystem.Data.ReadJsonOrDefault<HostSettings>( CHOICES );
	}

	// returns the maps the player marked
	public static HashSet<string> LoadFavorites()
	{
		return FileSystem.Data.ReadJsonOrDefault( FAVORITES, new HashSet<string>() );
	}

	public static void SaveFavorites( HashSet<string> maps )
	{
		FileSystem.Data.CreateDirectory( System.IO.Path.GetDirectoryName( FAVORITES ) );
		FileSystem.Data.WriteJson( FAVORITES, maps );
	}

	// has the bridge start a server and returns its address, throwing if it cannot
	public static async Task<string> Start( BridgeConnection bridge, HostSettings settings )
	{
		FileSystem.Data.CreateDirectory( System.IO.Path.GetDirectoryName( CHOICES ) );
		FileSystem.Data.WriteJson( CHOICES, settings );
		var status = await bridge.AskHost( HostFrame.Start, settings );
		return status.State == HostState.Running ? status.Address : throw new InvalidOperationException( status.Problem );
	}

	// waits for the server to answer, throwing if it stops before or takes too long; is_wanted tells whether the player still waits
	public static async Task WaitUntilUp( BridgeConnection bridge, Func<bool> is_wanted )
	{
		var end = RealTime.Now + MAX_START_SECONDS;

		while ( is_wanted() )
		{
			try
			{
				await ServerQuery.GetInfo( bridge );
				return;
			}
			catch ( TimeoutException )
			{
				if ( !is_wanted() )
					return;

				var status = await bridge.AskHost( HostFrame.Status );

				if ( status.State != HostState.Running || RealTime.Now > end )
					throw new InvalidOperationException( status.Problem.Length > 0 ? status.Problem : "the server did not start" );
			}
		}
	}
}
