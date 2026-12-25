using System;
using System.Threading.Tasks;

// where the servers in a list come from
public enum ServerSource
{
	Internet,
	Favorites,
	Recent,
	Friends,
	Local
}

// a list of gmod servers that fills up as they answer
public sealed class ServerBrowser
{
	private const string OLD_BRIDGE = "unexpected frame";

	private static readonly Dictionary<ServerSource, string> STEAM_LISTS = new()
	{
		[ServerSource.Internet] = "internet",
		[ServerSource.Favorites] = "favorites",
		[ServerSource.Recent] = "history",
		[ServerSource.Friends] = "friends",
		[ServerSource.Local] = "lan"
	};

	private readonly Dictionary<string, ListedServer> servers = new();
	private BridgeConnection current;

	public IReadOnlyCollection<ListedServer> Servers => servers.Values;

	// true until every server had time to answer
	public bool IsReading => current is not null;

	// why the list could not be had, or nothing
	public string Problem { get; private set; } = "";

	// changes with every server that is added
	public int Version { get; private set; }

	// starts over with another list, returning once it is complete
	public async Task Read( ServerSource source )
	{
		Stop();
		servers.Clear();
		Problem = "";
		Version++;
		using var bridge = new BridgeConnection();
		current = bridge;

		var known = source switch
		{
			ServerSource.Favorites => KnownServers.Favorites.ToList(),
			ServerSource.Recent => KnownServers.Played.ToList(),
			_ => []
		};

		foreach ( var server in known )
		{
			Add( new ListedServer { Address = server.Address, Name = server.Name } );
		}

		try
		{
			await bridge.Connect( PairingCode.Load() );
			var asking = GameTask.WhenAll( known.Select( server => Ask( server.Address, bridge ) ) );
			await bridge.ReadServers( STEAM_LISTS[source], details => AddAll( details, bridge ) );
			await asking;
		}
		catch ( Exception error )
		{
			if ( current == bridge )
				Problem = error.Message.StartsWith( OLD_BRIDGE ) ? "the bridge is an older version that has no server list" : error.Message;
		}
		finally
		{
			if ( current == bridge )
				Stop();
		}
	}

	// stops asking, keeping the servers that answered
	public void Stop()
	{
		current?.Dispose();
		current = null;
		Version++;
	}

	// asks a server about itself, leaving it as it is if it does not answer
	private async Task Ask( string address, BridgeConnection reader )
	{
		using var bridge = new BridgeConnection();

		try
		{
			await bridge.Connect( PairingCode.Load() );
			await bridge.Open( address );
			var start = RealTime.Now;
			var ping = 0;
			bridge.OnDatagram += _ => ping = ping == 0 ? (int)((RealTime.Now - start) * 1000) : ping;
			var info = await ServerQuery.GetInfo( bridge );

			if ( current == reader )
				Add( ListedServer.From( address, info, ping ) );
		}
		catch ( Exception error )
		{
			Log.Info( $"{address} did not say how it is: {error.Message}" );
		}
	}

	// adds servers as steam describes them
	private void AddAll( byte[] details, BridgeConnection reader )
	{
		if ( current != reader )
			return;

		for ( var offset = 0; offset + ListedServer.SIZE <= details.Length; offset += ListedServer.SIZE )
		{
			Add( ListedServer.Parse( details.AsSpan( offset, ListedServer.SIZE ) ) );
		}
	}

	private void Add( ListedServer server )
	{
		servers[server.Address] = server;
		Version++;
	}
}
