using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace TerrysMod;

// gmod servers as steam knows them, passed on in the form steam describes them in
public sealed class ServerList : IDisposable
{
	private const string LIBRARY = "steam_api64";
	private const uint GMOD_APP = 4000;
	private const int DETAILS_SIZE = 372;
	private const int MAX_BATCH = 128;
	private const int POLL_MS = 50;

	// steam says nothing at all about a list that is empty
	private const int START_MS = 3000;

	private readonly IntPtr steam = SteamAPI_SteamMatchmakingServers_v002();
	private readonly ConcurrentQueue<int> answered = new();
	private readonly Delegate[] listeners;
	private readonly IntPtr functions = Marshal.AllocHGlobal( 3 * IntPtr.Size );
	private readonly IntPtr listener = Marshal.AllocHGlobal( IntPtr.Size );
	private readonly IntPtr request;
	private bool is_complete;

	// starts asking for one of steam's lists, throwing if there is no such list
	private ServerList( string kind )
	{
		listeners =
		[
			new ServerListener( ( _, _, index ) => answered.Enqueue( index ) ),
			new ServerListener( ( _, _, _ ) => { } ),
			new ServerListener( ( _, _, _ ) => is_complete = true )
		];

		// steam calls an object of c++, which starts with the address of a list of its functions
		for ( var i = 0; i < listeners.Length; i++ )
		{
			Marshal.WriteIntPtr( functions, i * IntPtr.Size, Marshal.GetFunctionPointerForDelegate( listeners[i] ) );
		}

		Marshal.WriteIntPtr( listener, functions );
		var no_filters = IntPtr.Zero;

		request = kind switch
		{
			"internet" => SteamAPI_ISteamMatchmakingServers_RequestInternetServerList( steam, GMOD_APP, ref no_filters, 0, listener ),
			"lan" => SteamAPI_ISteamMatchmakingServers_RequestLANServerList( steam, GMOD_APP, listener ),
			"friends" => SteamAPI_ISteamMatchmakingServers_RequestFriendsServerList( steam, GMOD_APP, ref no_filters, 0, listener ),
			"favorites" => SteamAPI_ISteamMatchmakingServers_RequestFavoritesServerList( steam, GMOD_APP, ref no_filters, 0, listener ),
			"history" => SteamAPI_ISteamMatchmakingServers_RequestHistoryServerList( steam, GMOD_APP, ref no_filters, 0, listener ),
			_ => throw new InvalidOperationException( $"no server list {kind}" )
		};
	}

	// passes on the servers of a list as they answer, until all of them had time to
	public static async Task Read( string kind, SteamUser user, Func<byte[], Task> send, CancellationToken stop )
	{
		using var list = new ServerList( kind );
		var start = Environment.TickCount64;

		while ( true )
		{
			user.Update();

			while ( list.answered.Count > 0 )
			{
				await send( list.TakeBatch() );
			}

			if ( list.is_complete || Environment.TickCount64 - start > START_MS && !SteamAPI_ISteamMatchmakingServers_IsRefreshing( list.steam, list.request ) )
				return;

			await Task.Delay( POLL_MS, stop );
		}
	}

	// returns what steam knows of the next few servers that answered
	private byte[] TakeBatch()
	{
		var batch = new byte[Math.Min( answered.Count, MAX_BATCH ) * DETAILS_SIZE];

		for ( var offset = 0; offset < batch.Length && answered.TryDequeue( out var index ); offset += DETAILS_SIZE )
		{
			var details = SteamAPI_ISteamMatchmakingServers_GetServerDetails( steam, request, index );
			Marshal.Copy( details, batch, offset, DETAILS_SIZE );
		}

		return batch;
	}

	// stops asking
	public void Dispose()
	{
		if ( request != IntPtr.Zero )
			SteamAPI_ISteamMatchmakingServers_ReleaseRequest( steam, request );

		Marshal.FreeHGlobal( listener );
		Marshal.FreeHGlobal( functions );
	}

	private delegate void ServerListener( IntPtr self, IntPtr request, int index );

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_SteamMatchmakingServers_v002();

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_ISteamMatchmakingServers_RequestInternetServerList( IntPtr steam, uint app, ref IntPtr filters, uint filter_count, IntPtr listener );

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_ISteamMatchmakingServers_RequestLANServerList( IntPtr steam, uint app, IntPtr listener );

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_ISteamMatchmakingServers_RequestFriendsServerList( IntPtr steam, uint app, ref IntPtr filters, uint filter_count, IntPtr listener );

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_ISteamMatchmakingServers_RequestFavoritesServerList( IntPtr steam, uint app, ref IntPtr filters, uint filter_count, IntPtr listener );

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_ISteamMatchmakingServers_RequestHistoryServerList( IntPtr steam, uint app, ref IntPtr filters, uint filter_count, IntPtr listener );

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_ISteamMatchmakingServers_GetServerDetails( IntPtr steam, IntPtr request, int index );

	[DllImport( LIBRARY )]
	[return: MarshalAs( UnmanagedType.I1 )]
	private static extern bool SteamAPI_ISteamMatchmakingServers_IsRefreshing( IntPtr steam, IntPtr request );

	[DllImport( LIBRARY )]
	private static extern void SteamAPI_ISteamMatchmakingServers_ReleaseRequest( IntPtr steam, IntPtr request );
}
