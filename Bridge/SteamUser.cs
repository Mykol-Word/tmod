using System.Runtime.InteropServices;
using System.Text;

namespace TerrysMod;

// the steam account signed in on this machine, acting as a gmod player
public sealed class SteamUser : IDisposable
{
	private const string LIBRARY = "steam_api64";
	private const string GMOD_APP = "4000";
	private const int MAX_TICKET = 1024;
	private const int MAX_PATH = 1024;
	private const int MAX_VOICE = 16 * 1024;
	private const int MAX_SAMPLES = 60 * 1024;
	private const int VOICE_OK = 0;
	private const int VOICE_OFF = 2;

	// steam is signed in to once for everything that needs it at the same time
	private static readonly object sign_in = new();
	private static int users;

	private readonly IntPtr user;
	private readonly IntPtr workshop;
	private uint ticket_handle;

	// signs in to steam as gmod, throwing if steam is closed or the account does not own it
	public SteamUser()
	{
		Environment.SetEnvironmentVariable( "SteamAppId", GMOD_APP );

		lock ( sign_in )
		{
			if ( users == 0 && !SteamAPI_Init() )
				throw new InvalidOperationException( "steam is not running, or this account does not own garry's mod" );

			users++;
		}

		user = SteamAPI_SteamUser_v020();
		workshop = SteamAPI_SteamUGC_v014();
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

	// asks steam to download a workshop item, before anything else if it is urgent, returning false if it will not
	public bool DownloadItem( ulong id, bool is_urgent )
	{
		return SteamAPI_ISteamUGC_DownloadItem( workshop, id, is_urgent );
	}

	// lets steam carry on with what it was asked
	public void Update()
	{
		lock ( sign_in )
		{
			SteamAPI_RunCallbacks();
		}
	}

	// returns steam's flags for how far along a workshop item is
	public uint GetItemState( ulong id )
	{
		return SteamAPI_ISteamUGC_GetItemState( workshop, id );
	}

	// returns how many bytes of a workshop item are here, or zeros before its download starts
	public (ulong Received, ulong Total) GetItemProgress( ulong id )
	{
		SteamAPI_ISteamUGC_GetItemDownloadInfo( workshop, id, out var received, out var total );
		return (received, total);
	}

	// returns where an installed workshop item is and when it was made
	public (string Path, uint Version) GetItemPlace( ulong id )
	{
		var path = new byte[MAX_PATH];

		if ( !SteamAPI_ISteamUGC_GetItemInstallInfo( workshop, id, out _, path, MAX_PATH, out var version ) )
			throw new InvalidOperationException( $"steam does not have {id}" );

		return (Encoding.UTF8.GetString( path ).TrimEnd( '\0' ), version);
	}

	// returns where gmod is installed, throwing if it is not
	public string GetGameFolder()
	{
		var apps = SteamAPI_SteamApps_v008();
		var app = uint.Parse( GMOD_APP );
		var path = new byte[MAX_PATH];

		if ( !SteamAPI_ISteamApps_BIsAppInstalled( apps, app ) )
			throw new InvalidOperationException( "garry's mod is not installed" );

		SteamAPI_ISteamApps_GetAppInstallDir( apps, app, path, MAX_PATH );
		return Encoding.UTF8.GetString( path ).TrimEnd( '\0' );
	}

	// turns the player's microphone on or off for this
	public void RecordVoice( bool is_on )
	{
		if ( is_on )
			SteamAPI_ISteamUser_StartVoiceRecording( user );
		else
			SteamAPI_ISteamUser_StopVoiceRecording( user );
	}

	// returns what was said since the last time as servers pass it on, which is empty if that was nothing, or null once the microphone is off
	public byte[] ReadVoice()
	{
		var data = new byte[MAX_VOICE];
		var result = SteamAPI_ISteamUser_GetVoice( user, true, data, MAX_VOICE, out var length, false, IntPtr.Zero, 0, IntPtr.Zero, 0 );
		return result == VOICE_OFF ? null : result == VOICE_OK ? data[..(int)length] : [];
	}

	// returns the 16 bit samples of what someone said, or nothing if it is malformed
	public byte[] DecodeVoice( byte[] data, uint rate )
	{
		var samples = new byte[MAX_SAMPLES];
		return SteamAPI_ISteamUser_DecompressVoice( user, data, (uint)data.Length, samples, MAX_SAMPLES, out var length, rate ) == VOICE_OK ? samples[..(int)length] : [];
	}

	// cancels the ticket, and signs out if nothing else needs steam
	public void Dispose()
	{
		CancelTicket();

		lock ( sign_in )
		{
			if ( --users == 0 )
				SteamAPI_Shutdown();
		}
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

	[DllImport( LIBRARY )]
	private static extern void SteamAPI_ISteamUser_StartVoiceRecording( IntPtr user );

	[DllImport( LIBRARY )]
	private static extern void SteamAPI_ISteamUser_StopVoiceRecording( IntPtr user );

	[DllImport( LIBRARY )]
	private static extern int SteamAPI_ISteamUser_GetVoice( IntPtr user, [MarshalAs( UnmanagedType.I1 )] bool wants_data, byte[] data, uint max_length, out uint length, [MarshalAs( UnmanagedType.I1 )] bool unused, IntPtr unused_samples, uint unused_max, IntPtr unused_length, uint unused_rate );

	[DllImport( LIBRARY )]
	private static extern int SteamAPI_ISteamUser_DecompressVoice( IntPtr user, byte[] data, uint length, byte[] samples, uint max_samples, out uint samples_length, uint rate );

	[DllImport( LIBRARY )]
	private static extern void SteamAPI_RunCallbacks();

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_SteamApps_v008();

	[DllImport( LIBRARY )]
	[return: MarshalAs( UnmanagedType.I1 )]
	private static extern bool SteamAPI_ISteamApps_BIsAppInstalled( IntPtr apps, uint app );

	[DllImport( LIBRARY )]
	private static extern uint SteamAPI_ISteamApps_GetAppInstallDir( IntPtr apps, uint app, byte[] path, uint max_length );

	[DllImport( LIBRARY )]
	private static extern IntPtr SteamAPI_SteamUGC_v014();

	[DllImport( LIBRARY )]
	[return: MarshalAs( UnmanagedType.I1 )]
	private static extern bool SteamAPI_ISteamUGC_DownloadItem( IntPtr workshop, ulong id, [MarshalAs( UnmanagedType.I1 )] bool is_urgent );

	[DllImport( LIBRARY )]
	private static extern uint SteamAPI_ISteamUGC_GetItemState( IntPtr workshop, ulong id );

	[DllImport( LIBRARY )]
	[return: MarshalAs( UnmanagedType.I1 )]
	private static extern bool SteamAPI_ISteamUGC_GetItemDownloadInfo( IntPtr workshop, ulong id, out ulong received, out ulong total );

	[DllImport( LIBRARY )]
	[return: MarshalAs( UnmanagedType.I1 )]
	private static extern bool SteamAPI_ISteamUGC_GetItemInstallInfo( IntPtr workshop, ulong id, out ulong size, byte[] path, uint max_length, out uint version );
}
