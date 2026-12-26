using System.IO.Pipes;
using System.Text;

namespace TerrysMod;

// the bridge's second program, which is signed in to steam and does what the first one asks until that closes the pipe
public static class SteamHelper
{
	// makes the bridge run as this
	public const string WORD = "--steam";

	private static SteamAccount account;
	private static ServerList servers;

	// answers everything asked through a pipe
	public static void Run( string name )
	{
		using var pipe = new NamedPipeClientStream( ".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly );
		pipe.Connect();
		using var reader = new BinaryReader( pipe, Encoding.UTF8 );
		using var writer = new BinaryWriter( pipe, Encoding.UTF8 );

		try
		{
			Reply( writer, () =>
			{
				account = new SteamAccount();
				return [];
			} );

			while ( account is not null )
			{
				var call = (SteamCall)reader.ReadByte();
				var number = reader.ReadUInt64();
				var is_on = reader.ReadBoolean();
				var data = reader.ReadBytes( reader.ReadInt32() );
				Reply( writer, () => Answer( call, number, is_on, data ) );
			}
		}
		catch ( IOException )
		{
			// the bridge needs steam no longer
		}

		servers?.Dispose();
		account?.Dispose();
	}

	private static void Reply( BinaryWriter writer, Func<byte[]> work )
	{
		byte[] reply;
		var is_good = true;

		try
		{
			reply = work();
		}
		catch ( Exception error )
		{
			is_good = false;
			reply = Encoding.UTF8.GetBytes( error.Message );
		}

		writer.Write( is_good );
		writer.Write( reply.Length );
		writer.Write( reply );
		writer.Flush();
	}

	private static byte[] Answer( SteamCall call, ulong number, bool is_on, byte[] data )
	{
		switch ( call )
		{
			case SteamCall.CreateTicket:
				return account.CreateTicket();
			case SteamCall.DownloadItem:
				return BitConverter.GetBytes( account.DownloadItem( number, is_on ) );
			case SteamCall.Update:
				account.Update();
				return [];
			case SteamCall.GetItemState:
				return BitConverter.GetBytes( account.GetItemState( number ) );
			case SteamCall.GetItemProgress:
				var (received, total) = account.GetItemProgress( number );
				return [.. BitConverter.GetBytes( received ), .. BitConverter.GetBytes( total )];
			case SteamCall.GetItemPlace:
				var (path, version) = account.GetItemPlace( number );
				return [.. BitConverter.GetBytes( version ), .. Encoding.UTF8.GetBytes( path )];
			case SteamCall.GetGameFolder:
				return Encoding.UTF8.GetBytes( account.GetGameFolder() );
			case SteamCall.RecordVoice:
				account.RecordVoice( is_on );
				return [];
			case SteamCall.ReadVoice:
				return Mark( account.ReadVoice() );
			case SteamCall.DecodeVoice:
				return account.DecodeVoice( data, (uint)number );
			case SteamCall.StartServerList:
				servers?.Dispose();
				servers = null;
				servers = new ServerList( Encoding.UTF8.GetString( data ) );
				return [];
			case SteamCall.TakeServers:
				account.Update();
				return Mark( servers.Take() );
			default:
				throw new InvalidOperationException( $"steam cannot be asked {call}" );
		}
	}

	// puts a 1 before something, or gives a 0 for nothing
	private static byte[] Mark( byte[] data )
	{
		return data is null ? [0] : [1, .. data];
	}
}
