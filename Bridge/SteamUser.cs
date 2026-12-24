using System.Runtime.InteropServices;

namespace TerrysMod;

// the steam account signed in on this machine, acting as a gmod player
public sealed class SteamUser : IDisposable
{
	private const string LIBRARY = "steam_api64";
	private const string GMOD_APP = "4000";
	private const int MAX_TICKET = 1024;

	private readonly IntPtr user;
	private uint ticket_handle;

	// signs in to steam as gmod, throwing if steam is closed or the account does not own it
	public SteamUser()
	{
		Environment.SetEnvironmentVariable( "SteamAppId", GMOD_APP );

		if ( !SteamAPI_Init() )
			throw new InvalidOperationException( "steam is not running, or this account does not own garry's mod" );

		user = SteamAPI_SteamUser_v020();
	}

	// returns the player's steam id followed by a new ticket, cancelling the last one
	public byte[] CreateTicket()
	{
		CancelTicket();

		var ticket = new byte[MAX_TICKET];
		ticket_handle = SteamAPI_ISteamUser_GetAuthSessionTicket( user, ticket, MAX_TICKET, out var length );

		if ( ticket_handle == 0 )
			throw new InvalidOperationException( "steam did not issue a ticket" );

		return [.. BitConverter.GetBytes( SteamAPI_ISteamUser_GetSteamID( user ) ), .. ticket.AsSpan( 0, (int)length )];
	}

	// cancels the ticket and signs out
	public void Dispose()
	{
		CancelTicket();
		SteamAPI_Shutdown();
	}

	// tells steam the last ticket is no longer in use
	private void CancelTicket()
	{
		if ( ticket_handle != 0 )
			SteamAPI_ISteamUser_CancelAuthTicket( user, ticket_handle );

		ticket_handle = 0;
	}

	[DllImport( LIBRARY )]
	[return: MarshalAs( UnmanagedType.I1 )]
	private static extern bool SteamAPI_Init();

	[DllImport( LIBRARY )]
	private static extern void SteamAPI_Shutdown();

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_SteamUser_v020();

	[DllImport( LIBRARY )]
	private static extern ulong SteamAPI_ISteamUser_GetSteamID( IntPtr user );

	[DllImport( LIBRARY )]
	private static extern uint SteamAPI_ISteamUser_GetAuthSessionTicket( IntPtr user, byte[] ticket, int max_length, out uint length );

	[DllImport( LIBRARY )]
	private static extern void SteamAPI_ISteamUser_CancelAuthTicket( IntPtr user, uint ticket_handle );
}
