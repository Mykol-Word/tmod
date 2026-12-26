using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace TerrysMod;

// what the bridge asks of the program that is signed in to steam
public enum SteamCall : byte
{
	CreateTicket,
	DownloadItem,
	Update,
	GetItemState,
	GetItemProgress,
	GetItemPlace,
	GetGameFolder,
	RecordVoice,
	ReadVoice,
	DecodeVoice,
	StartServerList,
	TakeServers
}

// the steam account signed in on this machine, acting as a gmod player in a program of its own, since steam takes gmod to be running until that program ends
public sealed class SteamUser : IDisposable
{
	private const int START_MS = 10000;
	private const int STOP_MS = 1000;

	private static string game_folder;

	private readonly NamedPipeServerStream pipe;
	private readonly Process process;
	private readonly BinaryWriter writer;
	private readonly BinaryReader reader;
	private readonly object turn = new();

	// signs in to steam as gmod, throwing if steam is closed or the account does not own it
	public SteamUser()
	{
		var name = $"terrys-mod-{Guid.NewGuid():N}";
		pipe = new NamedPipeServerStream( name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly );
		writer = new BinaryWriter( pipe, Encoding.UTF8 );
		reader = new BinaryReader( pipe, Encoding.UTF8 );
		process = Process.Start( new ProcessStartInfo( Environment.ProcessPath, [SteamHelper.WORD, name] ) { UseShellExecute = false, CreateNoWindow = true } );

		try
		{
			ProcessGroup.Add( process );

			if ( !pipe.WaitForConnectionAsync().Wait( START_MS ) )
				throw new InvalidOperationException( "the program for steam did not start" );

			ReadReply();
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	// returns the player's steam id followed by a new ticket, cancelling the last one
	public byte[] CreateTicket()
	{
		return Ask( SteamCall.CreateTicket );
	}

	// asks steam to download a workshop item, before anything else if it is urgent, returning false if it will not
	public bool DownloadItem( ulong id, bool is_urgent )
	{
		return Ask( SteamCall.DownloadItem, id, is_urgent )[0] != 0;
	}

	// lets steam carry on with what it was asked
	public void Update()
	{
		Ask( SteamCall.Update );
	}

	// returns steam's flags for how far along a workshop item is
	public uint GetItemState( ulong id )
	{
		return BitConverter.ToUInt32( Ask( SteamCall.GetItemState, id ) );
	}

	// returns how many bytes of a workshop item are here, or zeros before its download starts
	public (ulong Received, ulong Total) GetItemProgress( ulong id )
	{
		var reply = Ask( SteamCall.GetItemProgress, id );
		return (BitConverter.ToUInt64( reply ), BitConverter.ToUInt64( reply, sizeof( ulong ) ));
	}

	// returns where an installed workshop item is and when it was made
	public (string Path, uint Version) GetItemPlace( ulong id )
	{
		var reply = Ask( SteamCall.GetItemPlace, id );
		return (Encoding.UTF8.GetString( reply.AsSpan( sizeof( uint ) ) ), BitConverter.ToUInt32( reply ));
	}

	// returns where gmod is installed, signing in only the first time, throwing if it is not
	public static string GetGameFolder( Func<SteamUser> sign_in )
	{
		return game_folder ??= Encoding.UTF8.GetString( sign_in().Ask( SteamCall.GetGameFolder ) );
	}

	// turns the player's microphone on or off for this
	public void RecordVoice( bool is_on )
	{
		Ask( SteamCall.RecordVoice, 0, is_on );
	}

	// returns what was said since the last time as servers pass it on, which is empty if that was nothing, or null once the microphone is off
	public byte[] ReadVoice()
	{
		var reply = Ask( SteamCall.ReadVoice );
		return reply[0] != 0 ? reply[1..] : null;
	}

	// returns the 16 bit samples of what someone said, or nothing if it is malformed
	public byte[] DecodeVoice( byte[] data, uint rate )
	{
		return Ask( SteamCall.DecodeVoice, rate, false, data );
	}

	// starts asking for one of steam's lists of servers, throwing if there is no such list
	public void StartServerList( string kind )
	{
		Ask( SteamCall.StartServerList, 0, false, Encoding.UTF8.GetBytes( kind ) );
	}

	// returns what steam knows of the next few servers that answered, or null once there are no more
	public byte[] TakeServers()
	{
		var reply = Ask( SteamCall.TakeServers );
		return reply[0] != 0 ? reply[1..] : null;
	}

	// signs out by ending the program that is signed in
	public void Dispose()
	{
		pipe.Dispose();

		if ( !process.WaitForExit( STOP_MS ) )
			process.Kill();

		process.Dispose();
	}

	private byte[] Ask( SteamCall call, ulong number = 0, bool is_on = false, byte[] data = null )
	{
		lock ( turn )
		{
			try
			{
				writer.Write( (byte)call );
				writer.Write( number );
				writer.Write( is_on );
				writer.Write( data?.Length ?? 0 );
				writer.Write( data ?? [] );
				writer.Flush();
				return ReadReply();
			}
			catch ( Exception error ) when ( error is IOException or ObjectDisposedException )
			{
				throw new InvalidOperationException( "the program for steam has stopped", error );
			}
		}
	}

	private byte[] ReadReply()
	{
		var is_good = reader.ReadBoolean();
		var reply = reader.ReadBytes( reader.ReadInt32() );
		return is_good ? reply : throw new InvalidOperationException( Encoding.UTF8.GetString( reply ) );
	}
}
