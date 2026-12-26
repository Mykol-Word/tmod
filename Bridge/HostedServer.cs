using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace TerrysMod;

// the player's own gmod server, which is facepunch's dedicated one and runs without a window
public sealed partial class HostedServer
{
	private const int SERVER_APP = 4020;
	private const string PROGRAM = "srcds_console_win64.exe";
	private const string CONFIG = "terrys_mod_host.cfg";
	private const string ADDON = "terrys_mod_host";
	private const long NEEDED_SPACE = 12L * 1024 * 1024 * 1024;
	private const int FIRST_PORT = 27015;
	private const int LAST_PORT = 27050;

	// with room for one it runs as a single player game, which nobody can connect to
	private const int MIN_PLAYERS = 2;
	private const int MAX_PLAYERS = 128;
	private const int MAX_TEXT = 256;
	private const int ABANDONED_MS = 60 * 1000;

	private const string LOCAL = "127.0.0.1";

	// makes whoever plays on this machine the host, as in gmod, and has everyone else download the server's addons
	private const string HOST_LUA = """
		local player = FindMetaTable( "Player" )

		function player:IsListenServerHost()
			return string.StartsWith( self:IPAddress(), "127." )
		end

		local commands = { changelevel = true, map = true, kick = true, kickid = true, banid = true, removeid = true, writeid = true, status = true, exec = true }

		-- what the host types is for the server if it knows it, and otherwise the player's own
		concommand.Add( "gmod_host", function( ply, _, words, line )
			if ( !IsValid( ply ) or !ply:IsListenServerHost() or !words[ 1 ] ) then return end

			if ( commands[ words[ 1 ] ] or ConVarExists( words[ 1 ] ) ) then
				game.ConsoleCommand( line .. "\n" )
			else
				ply:ConCommand( line )
			end
		end )

		for _, addon in ipairs( engine.GetAddons() ) do
			if ( addon.mounted and tonumber( addon.wsid ) ) then resource.AddWorkshop( addon.wsid ) end
		end
		""";

	private readonly Lock turn = new();
	private Process process;
	private Task installing = Task.CompletedTask;
	private float progress;
	private string problem = "";
	private int port;
	private int games;

	// where the server is: the folder named in server-folder.txt for those who have one already, or the bridge's own
	public static string Folder { get; } = FindFolder();

	private static string Manifest => Path.Combine( Folder, "steamapps", $"appmanifest_{SERVER_APP}.acf" );
	private static bool IsInstalled => File.Exists( Path.Combine( Folder, PROGRAM ) ) && File.Exists( Manifest ) && ReadManifest( "StateFlags" ) == 4;
	private bool IsRunning => process is { HasExited: false };

	// returns how the server is doing, with what it has to play once it is installed
	public HostStatus GetStatus()
	{
		lock ( turn )
		{
			if ( process is { HasExited: true } )
			{
				problem = "the server stopped by itself";
				process = null;
			}

			if ( !installing.IsCompleted )
				return new HostStatus( HostState.Installing, progress, "", "", [], [] );

			if ( !IsInstalled )
				return new HostStatus( HostState.Missing, 0, problem, "", [], [] );

			var state = IsRunning ? HostState.Running : HostState.Ready;
			return new HostStatus( state, 1, problem, IsRunning ? $"{LOCAL}:{port}" : "", ListMaps(), ReadGamemodes() );
		}
	}

	// starts downloading the server or its update, which goes on without the game
	public void Install()
	{
		lock ( turn )
		{
			if ( !installing.IsCompleted || IsRunning )
				return;

			problem = "";
			progress = 0;
			installing = Task.Run( Download );
		}
	}

	// starts the server in place of the one that runs, throwing if something about it is not allowed
	public void Start( HostSettings settings )
	{
		lock ( turn )
		{
			if ( !IsInstalled || !installing.IsCompleted )
				throw new InvalidOperationException( "the server is not installed" );

			if ( !SafeName().IsMatch( settings.Map ) || !SafeName().IsMatch( settings.Gamemode ) || !settings.Values.Keys.All( SafeName().IsMatch ) )
				throw new InvalidOperationException( "a map, gamemode or setting has a name that cannot be used" );

			Stop();
			problem = "";
			port = FindPort();
			WriteFiles( settings );

			// it needs a console of its own, even one nobody sees
			var start = new ProcessStartInfo( Path.Combine( Folder, PROGRAM ) ) { WorkingDirectory = Folder, UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };

			foreach ( var word in GetWords( settings ) )
			{
				start.ArgumentList.Add( word );
			}

			process = Process.Start( start );
			ProcessGroup.Add( process );
			Console.WriteLine( $"started a server with {settings.Gamemode} on {settings.Map}, port {port}" );
		}
	}

	// stops the server if it runs
	public void Stop()
	{
		lock ( turn )
		{
			if ( IsRunning )
			{
				process.Kill( true );
				process.WaitForExit();
				Console.WriteLine( "stopped the server" );
			}

			process = null;
		}
	}

	// counts a game that can use the server
	public void Enter()
	{
		Interlocked.Increment( ref games );
	}

	// forgets a game, stopping the server if none comes back in a while
	public async Task Leave()
	{
		if ( Interlocked.Decrement( ref games ) > 0 )
			return;

		await Task.Delay( ABANDONED_MS );

		if ( Volatile.Read( ref games ) == 0 )
			Stop();
	}

	private static string FindFolder()
	{
		var named = Path.Combine( Pairing.Folder, "server-folder.txt" );
		return File.Exists( named ) ? File.ReadAllText( named ).Trim() : Path.Combine( Pairing.Folder, "server" );
	}

	// has steamcmd get the server, noting why if it cannot
	private async Task Download()
	{
		try
		{
			Directory.CreateDirectory( Folder );

			if ( !IsInstalled && new DriveInfo( Path.GetPathRoot( Path.GetFullPath( Folder ) ) ).AvailableFreeSpace < NEEDED_SPACE )
				throw new InvalidOperationException( $"the server needs {NEEDED_SPACE >> 30} GB of free space to install" );

			await SteamTool.InstallApp( SERVER_APP, Folder, received =>
			{
				var size = ReadManifest( "SizeOnDisk" );
				progress = size > 0 ? Math.Min( 1, (float)received / size ) : 0;
			} );

			if ( !IsInstalled )
				throw new InvalidOperationException( "steamcmd could not install the server" );
		}
		catch ( Exception error )
		{
			Console.WriteLine( $"no server: {error.Message}" );
			problem = error.Message;
		}
	}

	// returns a number steam noted about the installed server, or 0
	private static long ReadManifest( string name )
	{
		try
		{
			return long.TryParse( Regex.Match( File.ReadAllText( Manifest ), $"\"{name}\"\\s+\"(\\d+)\"" ).Groups[1].Value, out var number ) ? number : 0;
		}
		catch ( IOException )
		{
			return 0;
		}
	}

	private static string[] ListMaps()
	{
		return Directory.GetFiles( Path.Combine( Folder, "garrysmod", "maps" ), "*.bsp" ).Select( Path.GetFileNameWithoutExtension ).ToArray();
	}

	private static Dictionary<string, string> ReadGamemodes()
	{
		var found = new Dictionary<string, string>();

		foreach ( var place in Directory.GetDirectories( Path.Combine( Folder, "garrysmod", "gamemodes" ) ) )
		{
			var name = Path.GetFileName( place );
			var about = Path.Combine( place, $"{name}.txt" );

			if ( File.Exists( about ) )
				found[name] = File.ReadAllText( about );
		}

		return found;
	}

	// returns a port no other server here uses
	private static int FindPort()
	{
		for ( var candidate = FIRST_PORT; candidate <= LAST_PORT; candidate++ )
		{
			using var socket = new Socket( AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp ) { ExclusiveAddressUse = true };

			try
			{
				socket.Bind( new IPEndPoint( IPAddress.Any, candidate ) );
				return candidate;
			}
			catch ( SocketException )
			{
			}
		}

		throw new InvalidOperationException( "every port for servers is in use" );
	}

	private IEnumerable<string> GetWords( HostSettings settings )
	{
		string[] words = ["-console", "-game", "garrysmod", "-port", $"{port}", "-nohltv", "-condebug", "-conclearlog"];

		if ( settings.Reach == HostReach.Alone )
			words = [.. words, "-ip", LOCAL];

		if ( settings.Collection > 0 )
			words = [.. words, "+host_workshop_collection", $"{settings.Collection}"];

		return
		[
			.. words,
			"+sv_lan", settings.Reach == HostReach.Internet ? "0" : "1",
			"+maxplayers", $"{Math.Clamp( settings.Players, MIN_PLAYERS, MAX_PLAYERS )}",
			"+servercfgfile", CONFIG,
			"+gamemode", settings.Gamemode,
			"+map", settings.Map
		];
	}

	// writes what the server reads as it starts
	private static void WriteFiles( HostSettings settings )
	{
		var values = new Dictionary<string, string>( settings.Values ) { ["hostname"] = settings.Name, ["sv_password"] = settings.Password };
		var game = Path.Combine( Folder, "garrysmod" );
		File.WriteAllLines( Path.Combine( game, "cfg", CONFIG ), values.Select( value => $"{value.Key} \"{Clean( value.Value )}\"" ) );

		var scripts = Path.Combine( game, "addons", ADDON, "lua", "autorun", "server" );
		Directory.CreateDirectory( scripts );
		File.WriteAllText( Path.Combine( scripts, $"{ADDON}.lua" ), HOST_LUA );
	}

	// returns a text without what would end it in a config
	private static string Clean( string text )
	{
		var clean = new string( text.Where( letter => !char.IsControl( letter ) && letter is not ('"' or ';') ).ToArray() );
		return clean.Length > MAX_TEXT ? clean[..MAX_TEXT] : clean;
	}

	[GeneratedRegex( @"\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,63}\z" )]
	private static partial Regex SafeName();
}
