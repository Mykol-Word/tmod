using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Vector = System.Numerics.Vector3;

// joins one gmod server and keeps the connection alive
public sealed class GameClient
{
	private const int MESSAGE_BITS = 6;
	private const int TABLE_BITS = 5;
	private const int GMOD_LENGTH_BITS = 20;
	private const float CAPTION_STEPS = 10;
	private const int USER_LENGTH_BITS = 11;

	// the one thing servers tell an entity itself
	private const int REMOVE_MARKS = 1;
	private const int MAX_SETTINGS = 255;
	private const double SEND_INTERVAL = 1 / 66.0;
	private const int EVENT_COUNT_BITS = 9;
	private const int EVENT_LENGTH_BITS = 11;
	private const int EVENT_LIST_LENGTH_BITS = 20;
	private const int CUSTOM_FILES = 4;
	private const int ANGLE_BITS = 16;
	private const int DAMAGE_TYPE_BITS = 32;
	private const int TEXT_VALUES = 4;
	private const int CONVAR_NOT_FOUND = 1;
	private const double RETRY_SECONDS = 1;
	private const string BAD_CHALLENGE = "#GameUI_ServerRejectBadChallenge";
	private const int MAX_CHALLENGES = 5;
	private const double TIMEOUT_SECONDS = 30;

	// how long a server may be silent before something seems wrong
	private const double PROBLEM_SECONDS = 4;

	// frame times are sent as whole numbers
	private const float FRAME_SCALE = 100000;

	// the longest the game may be held up between ticks before that no longer counts as the server being silent
	private const double MAX_TICK_SECONDS = 1;
	private const string LUA_TABLE = "client_lua_files";
	private const int LENGTH_BITS = 32;
	private const string PLAYER_TABLE = "userinfo";

	// servers name the engine's old codec even where voices are packed by steam, which is always
	private static readonly string[] VOICE_CODECS = ["", "steam", "vaudio_speex"];
	private const int VOICE_BAN_WORDS = 4;
	private const string DOWNLOAD_TABLE = "downloadables";
	private const string ADDON = ".gma";

	// how many files from elsewhere are on their way at once
	private const int MAX_ARRIVING = 8;
	private const string BASELINE_TABLE = "instancebaseline";
	private const string MODEL_TABLE = "modelprecache";
	private const string EFFECT_TABLE = "EffectDispatch";
	private const string DECAL_TABLE = "decalprecache";
	private const string LIGHT_TABLE = "lightstyles";
	private const string PARTICLE_TABLE = "ParticleEffectNames";
	private const string SOUND_TABLE = "soundprecache";
	private const string NAME_TABLE = "networkstring";
	private const string VARIABLE_TABLE = "networkvars";
	private const string CLASS_PROPERTY = "m_RealClassName";

	// gmod build this client matches, for servers that do not say which they run
	public const string GAME_VERSION = "2026.04.29";
	private static readonly int GAME_BUILD = ReadBuild( GAME_VERSION );

	// the version the server runs, which this then claims to be
	public string GameVersion { get; }

	private readonly Action<byte[]> send;
	private readonly SteamTicket ticket;
	private readonly PacketAssembler assembler = new();
	private readonly HashSet<string> logged = new();
	private readonly List<StringTable> tables = new();
	private readonly Queue<int> downloads = new();
	private readonly Queue<(int Index, Task<bool> Arrival)> arriving = new();
	private int download_count;
	private readonly List<int> new_weapons = new();
	private readonly Queue<(int Sequence, int Command)> sent_commands = new();
	private readonly int client_challenge = Random.Shared.Next();

	private NetChannel channel;
	private double last_handshake;
	private double last_received;
	private double now;
	private double last_sent;
	private string downloading;
	private uint transfer;
	private int server_challenge;
	private int bad_challenges;
	private int server_count = -1;
	private int server_tick;

	// how often what to download was decided anew
	private int map_count;

	public Dictionary<string, string> UserInfo { get; } = new()
	{
		["name"] = "unnamed",
		["rate"] = "1048576",
		["cl_updaterate"] = "66",
		["cl_cmdrate"] = "66",
		["cl_interp"] = "0.1",
		["cl_interp_ratio"] = "2",

		// keeps servers from sending back what the player's own weapons do, which lua here already did
		["cl_predict"] = "1",
		["cl_predictweapons"] = "1",
		["gmod_language"] = "en",
		["cl_defaultweapon"] = "weapon_physgun"
	};

	public string Password { get; init; } = "";
	public SignonState State { get; private set; } = SignonState.Challenge;
	public string DisconnectReason { get; private set; }
	public string Map { get; private set; }

	public string MapPath => $"maps/{Map.ToLowerInvariant()}.bsp";

	// tells the server's map from others of the same name, see BspFile.GetHash
	public byte[] MapHash { get; private set; }
	public string Gamemode { get; private set; }
	public string ServerName { get; private set; }

	// the web page the server wants shown while joining, or nothing
	public string LoadingPage { get; private set; } = "";

	// how much of what the server offers is here, from 0 to 1
	public float DownloadShare => download_count == 0 ? 1 : 1 - (float)(downloads.Count + arriving.Count) / download_count;

	public int MaxPlayers { get; private set; }
	// what the suit the player wears still takes
	public int Armour { get; private set; }

	// marks that belong to the map and were not shown yet
	public Queue<MapDecal> MapDecals { get; } = new();

	public Dictionary<string, string> ServerConVars { get; } = new();
	public IReadOnlyList<StringTable> Tables => tables;
	public LuaFiles Lua { get; } = new();
	public EntityList Entities { get; } = new();
	public CommandSender Commands { get; } = new();
	public NetworkVars NetworkVars { get; } = new();
	public GameEvents Events { get; } = new();

	// how many seconds the server took for its last frame, and how much that varies
	public (float Time, float Deviation) ServerFrame { get; private set; }

	// how long ago the server last said something, and whether that is too long
	public double Silence => now - last_received;
	public bool IsTimingOut => Silence > PROBLEM_SECONDS;

	// seconds of game time in one server tick
	public float TickInterval { get; private set; }

	// entity index of the player this client controls
	public int PlayerIndex { get; private set; }

	public Entity Player => Entities.Find( PlayerIndex );

	// the last of the player's commands that the latest snapshot includes
	public int ProcessedCommand { get; private set; }

	// the names of the files the server offers
	public IEnumerable<string> Offered => FindTable( DOWNLOAD_TABLE ).Entries.Select( file => file.Name );

	// tells whether a file the server offers is already here
	public Func<string, bool> HasFile { get; init; } = _ => false;

	// gets a file from somewhere other than the server, giving false if the server has to be asked
	public Func<string, Task<bool>> FetchFile { get; init; } = _ => Task.FromResult( false );

	// finds a script as a server once sent it, by its hash, giving null if it was never here
	public Func<byte[], byte[]> FindScript { get; init; } = _ => null;

	// raised with each script the server sends, still packed
	public event Action<byte[]> OnScript;

	public event Action<string> OnLog;

	// raised with what joining is busy with, in words for the player
	public event Action<string> OnStep;

	// raised when the server leaves the map, before anything of the next one arrives
	public event Action OnMapLeft;

	// raised when all files are here, before the server puts the player on the map
	public event Action OnSpawning;

	// raised with each lua net message, which starts with the number of its name
	public event Action<BitReader> OnNetMessage;

	// raised with the contents of each message in the form lua used before net messages
	public event Action<BitReader> OnLuaUserMessage;

	// raised with lua the server wants run right away
	public event Action<string> OnLuaCommand;

	// invoked with a script the server sent again because it changed
	public event Action<string> OnLuaRefresh;

	// raised with what the server types into the player's console
	public event Action<string> OnConsoleCommand;

	public event Action<ChatLine> OnChat;

	// raised with text the server wants shown somewhere other than the chat
	public event Action<TextPlace, string> OnText;

	// raised with where damage to the player came from
	public event Action<Vector> OnDamage;

	// raised with what players say
	public event Action<VoicePacket> OnVoice;

	public event Action<Pickup> OnPickup;
	public event Action<ViewShake> OnShake;

	// tells the name of a sound that is to be shown as text and for how many seconds
	public event Action<string, float> OnCaption;
	public event Action<ScreenFade> OnFade;
	public event Action<HudText> OnHudText;

	// raised with something that happened once in the world
	public event Action<Entity> OnWorldEvent;

	// raised with the number of an entity that loses the marks on it
	public event Action<int> OnMarksRemoved;

	// raised with a sound that starts, changes or stops
	public event Action<SoundCue> OnSound;

	// raised with the pitch and yaw the server turns the player to
	public event Action<float, float> OnViewAngles;

	// raised with the path and contents of each file downloaded from the server
	public event Action<string, byte[]> OnFile;

	public GameClient( Action<byte[]> send, SteamTicket ticket, string game_version )
	{
		this.send = send;
		this.ticket = ticket;
		GameVersion = game_version;
		Entities.OnBaseline += AcknowledgeBaseline;
		Events.OnChanged += SendWantedEvents;
	}

	// returns true if a server runs a gmod from before the one this matches, which no current gmod can join either
	public static bool IsTooOld( int build )
	{
		return build > 0 && build < GAME_BUILD;
	}

	// returns the year, month and day of a version in one number, or 0 if it says something else
	public static int ReadBuild( string version )
	{
		return int.TryParse( version.Replace( ".", "" ), NumberStyles.None, CultureInfo.InvariantCulture, out var build ) ? build : 0;
	}

	// sends whatever is due, called many times a second with a clock in seconds
	public void Tick( double time )
	{
		if ( last_received == 0 )
			last_received = time;
		else
			last_received += Math.Max( time - now - MAX_TICK_SECONDS, 0 );

		now = time;

		if ( State == SignonState.None )
			return;

		if ( now - last_received > TIMEOUT_SECONDS )
		{
			Close( "timed out" );
			return;
		}

		if ( channel is null )
			RepeatHandshake();
		else
			Update();
	}

	// takes in one datagram from the server
	public void Receive( byte[] datagram )
	{
		try
		{
			var packet = assembler.Receive( datagram );

			if ( packet is null || State == SignonState.None )
				return;

			last_received = now;

			if ( BitConverter.ToInt32( packet ) == -1 )
				ReceiveHandshake( packet );
			else
				channel?.Receive( packet );
		}
		catch ( Exception error ) when ( error is InvalidDataException or IndexOutOfRangeException or ArgumentException )
		{
			Disconnect( $"malformed data from server: {error.Message}" );
		}
	}

	// runs a command on the server as this player
	public void SendCommand( string command )
	{
		var writer = Begin( ClientMessage.StringCommand );
		writer.WriteString( command );
		channel.SendReliable( writer );
	}

	// says something the way steam packs it
	public void SendVoice( byte[] data )
	{
		if ( State != SignonState.Full || data.Length * 8 > ushort.MaxValue )
			return;

		var writer = Begin( ClientMessage.VoiceData );
		writer.WriteUShort( (ushort)(data.Length * 8) );
		writer.WriteBytes( data );
		channel.Transmit( writer );
	}

	// sends a lua net message, returning false if the server's lua does not know its name
	public bool SendNetMessage( string name, BitWriter contents )
	{
		var id = FindNetworkString( name );

		if ( id == 0 )
			return false;

		var writer = Begin( ClientMessage.Gmod );
		writer.WriteBits( (uint)(8 + 16 + contents.Position), GMOD_LENGTH_BITS );
		writer.WriteByte( (byte)GmodMessage.Net );
		writer.WriteUShort( (ushort)id );
		writer.WriteBitsFrom( contents );
		channel.SendReliable( writer );
		return true;
	}

	// changes one of the player's settings and tells the server
	public void SetUserInfo( string name, string value )
	{
		UserInfo[name] = value;

		// joining sends every setting
		if ( channel is null )
			return;

		var writer = Begin( ClientMessage.SetConVar );
		writer.WriteByte( 1 );
		writer.WriteString( name );
		writer.WriteString( value );
		channel.SendReliable( writer );
	}

	// returns one of the server's settings, which it only sends if it was changed
	public float GetSetting( string name, float standard )
	{
		return ServerConVars.TryGetValue( name, out var text ) && float.TryParse( text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value ) ? value : standard;
	}

	// returns the class lua knows an entity by, or the engine's own name if the server sent none
	public string GetClassName( Entity entity )
	{
		var name = GetSharedName( entity.GetInt( CLASS_PROPERTY ) );
		return name.Length > 0 ? name : entity.Class.Name;
	}

	// returns the path of an entity's model, or nothing if it has none
	public string GetModelName( Entity entity )
	{
		return GetModelName( entity.GetInt( "m_nModelIndex" ) );
	}

	// returns the path of a numbered model or sprite, or nothing if there is no such one
	public string GetModelName( int number )
	{
		return GetEntry( MODEL_TABLE, number );
	}

	// returns the path of the model a weapon has in others' hands
	public string GetWorldModelName( Entity weapon )
	{
		return GetEntry( MODEL_TABLE, weapon.GetInt( "m_iWorldModelIndex" ) );
	}

	// returns the path of a numbered material, or nothing if there is no such material
	public string GetMaterialName( int number )
	{
		return GetSharedName( number );
	}

	// returns the name of a numbered variable lua networks on entities
	public string GetVariableName( int number )
	{
		return FindTable( VARIABLE_TABLE ).Entries.ElementAtOrDefault( number )?.Name ?? "";
	}

	// returns the number of a variable lua networks on entities, or -1 if there is none with that name
	public int FindVariable( string name )
	{
		var table = FindTable( VARIABLE_TABLE );
		var number = table.Find( name );
		return number < table.Entries.Count && table.Entries[number].Name.Equals( name, StringComparison.OrdinalIgnoreCase ) ? number : -1;
	}

	// returns the path of a numbered sound, or nothing if there is no such sound
	public string GetSoundName( int number )
	{
		return GetEntry( SOUND_TABLE, number );
	}

	// returns the name of a numbered effect, decal or particle system, or nothing if there is no such one
	public string GetEffectName( int number )
	{
		return GetEntry( EFFECT_TABLE, number );
	}

	public string GetDecalName( int number )
	{
		return GetEntry( DECAL_TABLE, number );
	}

	public string GetParticleName( int number )
	{
		return GetEntry( PARTICLE_TABLE, number );
	}

	// returns how bright lamps of a style are over time, or nothing if they stay as they are
	public string GetLightPattern( int style )
	{
		return FindTable( LIGHT_TABLE ).Entries.ElementAtOrDefault( style )?.Data is { } data ? Encoding.ASCII.GetString( data ).TrimEnd( '\0' ) : "";
	}

	// returns the name of a table's entry, or nothing if there is no such entry
	private string GetEntry( string table, int index )
	{
		var entries = FindTable( table ).Entries;
		return index >= 0 && index < entries.Count ? entries[index].Name : "";
	}

	// returns a name the server's lua shares, where 0 stands for none
	private string GetSharedName( int number )
	{
		return number > 0 ? GetEntry( NAME_TABLE, number ) : "";
	}

	// leaves the server, telling it why
	public void Disconnect( string reason )
	{
		if ( channel is not null && State != SignonState.None )
		{
			var writer = Begin( ClientMessage.Disconnect );
			writer.WriteString( reason );
			channel.Transmit( writer );
		}

		Close( reason );
	}

	// stops the connection on this side
	private void Close( string reason )
	{
		State = SignonState.None;
		DisconnectReason = reason;
		OnLog?.Invoke( $"disconnected: {reason}" );
	}

	// asks for a new challenge until the server lets the player in, as some only accept an answer to their latest
	private void RepeatHandshake()
	{
		if ( now - last_handshake < RETRY_SECONDS )
			return;

		last_handshake = now;
		Send( Challenge.Request( client_challenge ) );
	}

	// takes in an answer from before the netchannel exists
	private void ReceiveHandshake( byte[] packet )
	{
		if ( channel is not null )
			return;

		if ( Connectionless.Open( packet, (byte)'9' ) is { } refusal )
		{
			refusal.ReadInt();
			var reason = refusal.ReadString();

			// an answer to an older challenge can arrive after a newer one was given
			if ( reason != BAD_CHALLENGE || ++bad_challenges == MAX_CHALLENGES )
				Close( reason );

			return;
		}

		// servers print a line instead of refusing those they have blocked
		if ( Connectionless.Open( packet, (byte)'l' ) is { } printed )
		{
			Close( printed.ReadString().Trim() );
			return;
		}

		if ( Challenge.Parse( packet ) is { } challenge && challenge.ClientChallenge == client_challenge )
		{
			server_challenge = challenge.ServerChallenge;
			Send( new ConnectRequest
			{
				Challenge = challenge,
				PlayerName = UserInfo["name"],
				Password = Password,
				GameVersion = GameVersion,
				Ticket = ticket
			}.ToPacket() );
			return;
		}

		if ( Connectionless.Open( packet, (byte)'B' ) is not null )
			OpenChannel();
	}

	// starts the netchannel once the server accepts the player
	private void OpenChannel()
	{
		channel = new NetChannel( server_challenge, Send );
		channel.OnMessages += ReadMessages;
		channel.OnFile += ReceiveFile;

		var writer = new BitWriter();
		WriteUserInfo( writer );
		WriteSignonState( writer, SignonState.Connected );
		channel.SendReliable( writer );
		SetState( SignonState.Connected );
	}

	// sends a packet as however many datagrams it needs
	private void Send( byte[] packet )
	{
		foreach ( var datagram in assembler.Split( packet ) )
		{
			send( datagram );
		}
	}

	// handles every net message in a block
	private void ReadMessages( BitReader reader )
	{
		while ( State != SignonState.None && reader.Remaining >= MESSAGE_BITS )
		{
			ReadMessage( (ServerMessage)reader.ReadBits( MESSAGE_BITS ), reader );
		}
	}

	// handles one net message
	private void ReadMessage( ServerMessage message, BitReader reader )
	{
		switch ( message )
		{
			case ServerMessage.Nop:
				break;
			case ServerMessage.Disconnect:
				Close( reader.ReadString() );
				break;
			case ServerMessage.File:
				ReadFileRequest( reader );
				break;
			case ServerMessage.Tick:
				server_tick = reader.ReadInt();
				ServerFrame = (reader.ReadUShort() / FRAME_SCALE, reader.ReadUShort() / FRAME_SCALE);
				break;
			case ServerMessage.StringCommand:
				RunServerCommand( reader.ReadString() );
				break;
			case ServerMessage.SetConVar:
				ReadConVars( reader );
				break;
			case ServerMessage.SignonState:
				ReadSignonState( reader );
				break;
			case ServerMessage.Print:
				OnLog?.Invoke( reader.ReadString().TrimEnd() );
				break;
			case ServerMessage.ServerInfo:
				ReadServerInfo( reader );
				break;
			case ServerMessage.CreateStringTable:
				ReadNewTable( reader );
				break;
			case ServerMessage.UpdateStringTable:
				ReadTableUpdate( reader );
				break;
			case ServerMessage.UserMessage:
				var user_message = (UserMessage)reader.ReadByte();
				ReadUserMessage( user_message, new BitReader( reader.ReadPacked( (int)reader.ReadBits( USER_LENGTH_BITS ) ) ) );
				break;
			case ServerMessage.GameEventList:
				var count = (int)reader.ReadBits( EVENT_COUNT_BITS );
				Events.ReadList( new BitReader( reader.ReadPacked( (int)reader.ReadBits( EVENT_LIST_LENGTH_BITS ) ) ), count );
				break;
			case ServerMessage.GameEvent:
				ReadEvent( new BitReader( reader.ReadPacked( (int)reader.ReadBits( EVENT_LENGTH_BITS ) ) ) );
				break;
			case ServerMessage.PacketEntities:
				ReadEntities( reader );
				break;
			case ServerMessage.EntityMessage:
				ReadEntityMessage( reader );
				break;
			case ServerMessage.TempEntities:
				foreach ( var world_event in WorldEvents.Read( reader ) )
					OnWorldEvent?.Invoke( world_event );
				break;
			case ServerMessage.Sounds:
				foreach ( var cue in SoundCue.Read( reader ) )
					OnSound?.Invoke( cue );
				break;
			case ServerMessage.VoiceInit:
				ReadVoiceInit( reader );
				break;
			case ServerMessage.VoiceData:
				OnVoice?.Invoke( VoicePacket.Read( reader ) );
				break;
			case ServerMessage.FixAngle:
				ReadViewAngles( reader );
				break;
			case ServerMessage.GetConVarValue:
				AnswerConVar( reader );
				break;
			case ServerMessage.Gmod:
				var length = (int)reader.ReadBits( GMOD_LENGTH_BITS );
				ReadGmod( new BitReader( reader.ReadPacked( length ), length ) );
				break;
			case ServerMessage.Decal:
				MapDecals.Enqueue( MapDecal.Read( reader ) );
				break;
			// the classes are known and the view comes with the player
			case ServerMessage.ClassInfo:
			case ServerMessage.SetView:
				MessageSkipper.Skip( message, reader );
				break;
			default:
				LogOnce( $"message not supported: {message}" );
				MessageSkipper.Skip( message, reader );
				break;
		}
	}

	// changes a setting the server asks for, or leaves the command to the console
	private void RunServerCommand( string command )
	{
		var parts = command.Trim().Split( ' ', 2 );

		if ( parts.Length == 2 && UserInfo.ContainsKey( parts[0] ) )
			SetUserInfo( parts[0], parts[1].Trim( '"' ) );
		else
			OnConsoleCommand?.Invoke( command );
	}

	// handles the server refusing a download, or refuses a file it asks for
	private void ReadFileRequest( BitReader reader )
	{
		var id = reader.ReadBits( 32 );

		if ( !reader.ReadBit() )
		{
			if ( downloading is null || id != transfer )
				return;

			OnLog?.Invoke( $"server does not have {downloading}" );
			DownloadNext();
			return;
		}

		reader.ReadBit();
		reader.ReadInt();
		LogOnce( "server asked for a file, which is not supported" );

		var writer = Begin( ClientMessage.File );
		writer.WriteBits( id, 32 );
		writer.WriteBit( false );
		channel.SendReliable( writer );
	}

	// queues every file the server offers that is not here yet
	private void QueueDownloads()
	{
		var files = FindTable( DOWNLOAD_TABLE ).Entries;
		downloads.Clear();
		arriving.Clear();
		map_count++;

		// addons first, as they may hold what else is on the list
		foreach ( var i in Enumerable.Range( 0, files.Count ).OrderBy( i => files[i].Name.EndsWith( ADDON ) ? 0 : 1 ) )
		{
			downloads.Enqueue( i );
		}

		download_count = downloads.Count;
	}

	// starts getting the next few files that can come from elsewhere, an addon only on its own as it may hold what follows
	private void FetchAhead()
	{
		var files = FindTable( DOWNLOAD_TABLE ).Entries;

		while ( arriving.Count < MAX_ARRIVING && downloads.TryPeek( out var index ) )
		{
			var name = files[index].Name;

			if ( name.EndsWith( ADDON ) && arriving.Count > 0 )
				return;

			downloads.Dequeue();
			arriving.Enqueue( (index, HasFile( name ) ? Task.FromResult( true ) : FetchFile( name )) );

			if ( name.EndsWith( ADDON ) )
				return;
		}
	}

	// requests the next queued file, or carries on joining once there are none
	private async void DownloadNext()
	{
		downloading = null;
		var joined = map_count;
		(int Index, Task<bool> Arrival) next;

		do
		{
			FetchAhead();

			if ( !arriving.TryDequeue( out next ) )
			{
				FinishDownloads();
				return;
			}

			var is_here = await next.Arrival;

			// the server may have moved on to another map meanwhile
			if ( State == SignonState.None || map_count != joined )
				return;

			if ( !is_here )
				break;
		}
		while ( true );

		var index = next.Index;
		downloading = FindTable( DOWNLOAD_TABLE ).Entries[index].Name;
		transfer++;
		OnStep?.Invoke( $"downloading {downloading}" );

		var writer = Begin( ClientMessage.File );
		writer.WriteBits( transfer, 32 );
		writer.WriteBit( true );
		writer.WriteBit( false );
		writer.WriteInt( index );
		channel.SendReliable( writer );
	}

	// takes in a finished download, ignoring files that were not asked for
	private void ReceiveFile( string name, byte[] data )
	{
		if ( name != downloading )
		{
			OnLog?.Invoke( $"ignored {name}, which was not requested" );
			return;
		}

		OnFile?.Invoke( name, data );
		DownloadNext();
	}

	// tells the server who is joining and which lua files are wanted
	private void FinishDownloads()
	{
		var writer = new BitWriter();
		WriteClientInfo( writer );
		WriteLuaRequest( writer );
		WriteSignonState( writer, SignonState.New );
		channel.SendReliable( writer );
	}

	// stores server settings the client has to follow
	private void ReadConVars( BitReader reader )
	{
		var count = reader.ReadByte();

		for ( var i = 0; i < count; i++ )
		{
			ServerConVars[reader.ReadString()] = reader.ReadString();
		}
	}

	// follows the server to the next step of joining
	private void ReadSignonState( BitReader reader )
	{
		var state = (SignonState)reader.ReadByte();
		server_count = reader.ReadInt();

		if ( state == SignonState.ChangeLevel )
		{
			LeaveMap();
			return;
		}

		// a restarted server joins its players again without announcing it
		if ( state < State )
			LeaveMap();

		SetState( state );

		if ( state == SignonState.New )
		{
			QueueDownloads();
			DownloadNext();
			return;
		}

		// scripts make settings the server reads as it spawns the player
		if ( state == SignonState.Spawn )
			OnSpawning?.Invoke();

		var writer = new BitWriter();
		WriteSignonState( writer, state );
		channel.SendReliable( writer );
	}

	// appends every setting the server may want to know
	private void WriteUserInfo( BitWriter writer )
	{
		foreach ( var part in UserInfo.Chunk( MAX_SETTINGS ) )
		{
			writer.WriteBits( (uint)ClientMessage.SetConVar, MESSAGE_BITS );
			writer.WriteByte( (byte)part.Length );

			foreach ( var (name, value) in part )
			{
				writer.WriteString( name );
				writer.WriteString( value );
			}
		}
	}

	// goes back to where joining starts, keeping the connection
	private void LeaveMap()
	{
		if ( State <= SignonState.Connected )
			return;

		OnStep?.Invoke( "the server is changing the map" );
		downloads.Clear();
		arriving.Clear();
		map_count++;
		downloading = null;
		Commands.Reset();
		sent_commands.Clear();
		ProcessedCommand = 0;
		Events.Clear();
		SetState( SignonState.Connected );
		OnMapLeft?.Invoke();

		// what scripts still had to send was for the old map, except for settings
		channel.Forget();
		var writer = new BitWriter();
		WriteUserInfo( writer );
		channel.SendReliable( writer );
	}

	// stores what is being played
	private void ReadServerInfo( BitReader reader )
	{
		reader.ReadUShort();
		server_count = reader.ReadInt();
		reader.Skip( 2 + 32 + 16 );
		MapHash = reader.ReadBytes( 16 ).ToArray();
		PlayerIndex = reader.ReadByte() + 1;
		MaxPlayers = reader.ReadByte();
		TickInterval = reader.ReadFloat();
		reader.ReadByte();
		reader.ReadString();
		Map = reader.ReadString();
		reader.ReadString();
		ServerName = reader.ReadString();
		LoadingPage = reader.ReadString();
		Gamemode = reader.ReadString();

		// undocumented, 0xffff from a local server
		reader.ReadUShort();
		tables.Clear();
		Entities.Clear();
		OnStep?.Invoke( $"loading {Gamemode} on {Map}" );
	}

	// adds a string table with its first entries
	private void ReadNewTable( BitReader reader )
	{
		var name = reader.ReadString().TrimStart( ':' );
		var size_bits = (int)reader.ReadBits( TABLE_BITS );
		var count = (int)reader.ReadBits( size_bits + 1 );
		var length = (int)reader.ReadVarInt();
		var fixed_bits = 0;

		if ( reader.ReadBit() )
		{
			reader.ReadBits( 12 );
			fixed_bits = (int)reader.ReadBits( 4 );
		}

		var is_compressed = reader.ReadBit();
		var body = new BitReader( reader.ReadPacked( length ) );

		if ( is_compressed )
		{
			body.ReadInt();
			body = new BitReader( Lzss.Decompress( body.ReadBytes( body.ReadInt() ) ) );
		}

		var table = new StringTable( name, 1 << size_bits, fixed_bits );
		table.Update( body, count );
		tables.Add( table );
	}

	// applies changes to an existing string table
	private void ReadTableUpdate( BitReader reader )
	{
		var index = (int)reader.ReadBits( TABLE_BITS );
		var count = reader.ReadBit() ? reader.ReadUShort() : 1;
		var body = new BitReader( reader.ReadPacked( (int)reader.ReadBits( 20 ) ) );

		if ( index >= tables.Count )
			throw new InvalidDataException( $"update for string table {index} of {tables.Count}" );

		tables[index].Update( body, count );
	}

	// tells the server which starting values this client now has
	private void AcknowledgeBaseline( int tick, int baseline )
	{
		var writer = Begin( ClientMessage.BaselineAck );
		writer.WriteInt( tick );
		writer.WriteBits( (uint)baseline, 1 );
		channel.SendReliable( writer );
	}

	// takes in a snapshot, the first of which completes joining
	private void ReadEntities( BitReader reader )
	{
		Entities.Read( reader, server_tick, FindTable( BASELINE_TABLE ) );
		ShowNewWeapons();

		while ( sent_commands.TryPeek( out var sent ) && sent.Sequence <= channel.Acknowledged )
		{
			ProcessedCommand = sent_commands.Dequeue().Command;
		}

		if ( State != SignonState.Spawn )
			return;

		var writer = new BitWriter();
		WriteSignonState( writer, SignonState.Full );
		channel.SendReliable( writer );
		SetState( SignonState.Full );
	}

	// takes in a new direction for the player to look in
	private void ReadViewAngles( BitReader reader )
	{
		var is_relative = reader.ReadBit();
		var pitch = ReadAngle( reader );
		var yaw = ReadAngle( reader );
		ReadAngle( reader );

		var input = Commands.Input;
		OnViewAngles?.Invoke( is_relative ? input.Pitch + pitch : pitch, is_relative ? input.Yaw + yaw : yaw );
	}

	// turns the player to a direction
	public void Turn( float pitch, float yaw )
	{
		OnViewAngles?.Invoke( pitch, yaw );
	}

	// returns an angle from -180 to 180 degrees
	private static float ReadAngle( BitReader reader )
	{
		var angle = reader.ReadUShort() * 360f / (1 << ANGLE_BITS);
		return angle > 180 ? angle - 360 : angle;
	}

	// tells the server the value of one of our settings
	private void AnswerConVar( BitReader reader )
	{
		var cookie = reader.ReadInt();
		var name = reader.ReadString();
		var is_known = UserInfo.TryGetValue( name, out var value );

		var writer = Begin( ClientMessage.ConVarValue );
		writer.WriteInt( cookie );
		writer.WriteBits( is_known ? 0u : CONVAR_NOT_FOUND, 4 );
		writer.WriteString( name );
		writer.WriteString( value ?? "" );
		channel.SendReliable( writer );
	}

	// passes on an event, ignoring it if it is malformed
	private void ReadEvent( BitReader reader )
	{
		try
		{
			Events.Read( reader );
		}
		catch ( InvalidDataException error )
		{
			LogOnce( $"game event is malformed: {error.Message}" );
		}
	}

	// tells the server which events to send
	private void SendWantedEvents()
	{
		var writer = Begin( ClientMessage.ListenEvents );
		Events.WriteWanted( writer );
		channel.SendReliable( writer );
	}

	// takes in what the server says to a single entity
	private void ReadEntityMessage( BitReader reader )
	{
		var entity = (int)reader.ReadBits( MessageSkipper.EDICT_BITS );
		reader.Skip( MessageSkipper.CLASS_BITS );
		var contents = new BitReader( reader.ReadPacked( (int)reader.ReadBits( MessageSkipper.LENGTH_BITS ) ) );
		var kind = contents.ReadByte();

		if ( kind == REMOVE_MARKS )
			OnMarksRemoved?.Invoke( entity );
		else
			LogOnce( $"entity message not supported: {kind}" );
	}

	// handles a message from the server's game code, ignoring it if lua sent something else under its number
	private void ReadUserMessage( UserMessage message, BitReader reader )
	{
		try
		{
			HandleUserMessage( message, reader );
		}
		catch ( InvalidDataException error )
		{
			LogOnce( $"user message {message} is malformed: {error.Message}" );
		}
	}

	// passes on what a message says
	private void HandleUserMessage( UserMessage message, BitReader reader )
	{
		switch ( message )
		{
			case UserMessage.SayText:
				ReadChat( reader );
				break;
			case UserMessage.TextMsg:
				ReadText( reader );
				break;
			case UserMessage.Battery:
				Armour = (short)reader.ReadUShort();
				break;
			case UserMessage.Damage:
				ReadDamage( reader );
				break;
			case UserMessage.HudMsg:
				ReadHudText( reader );
				break;
			case UserMessage.ItemPickup:
				OnPickup?.Invoke( new Pickup( PickupKind.Item, reader.ReadString() ) );
				break;
			case UserMessage.AmmoPickup:
				OnPickup?.Invoke( new Pickup( PickupKind.Ammo, reader.ReadString(), (short)reader.ReadUShort() ) );
				break;
			case UserMessage.WeaponPickup:
				new_weapons.Add( reader.ReadInt() );
				break;
			case UserMessage.Shake:
				OnShake?.Invoke( new ViewShake( (ShakeCommand)reader.ReadByte(), reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat() ) );
				break;
			case UserMessage.CloseCaption:
				OnCaption?.Invoke( reader.ReadString(), reader.ReadUShort() / CAPTION_STEPS );
				break;
			case UserMessage.Fade:
				OnFade?.Invoke( new ScreenFade( reader.ReadFloat(), reader.ReadFloat(), (FadeFlags)reader.ReadUShort(), reader.ReadBits( 32 ) ) );
				break;
			case UserMessage.Lua:
				OnLuaUserMessage?.Invoke( reader );
				break;
			// servers pass no voices on to a player before they say that they want them, and who is muted is up to lua here
			case UserMessage.RequestState:
				SendCommand( "VModEnable 1" );
				SendCommand( $"vban {string.Join( ' ', new int[VOICE_BAN_WORDS] )}" );
				break;
			case UserMessage.NetworkVar:
				NetworkVars.Read( reader );
				break;
			// nothing in gmod shows these, or what they tell comes another way
			case UserMessage.Train:
			case UserMessage.ResetHud:
			case UserMessage.Rumble:
			case UserMessage.VoiceMask:
			case UserMessage.AmmoDenied:
			case UserMessage.Geiger:
				break;
			default:
				LogOnce( $"user message not supported: {message}" );
				break;
		}
	}

	// takes in how the server wants voices packed
	private void ReadVoiceInit( BitReader reader )
	{
		var codec = reader.ReadString();

		if ( reader.ReadByte() == byte.MaxValue )
			reader.ReadUShort();

		if ( !VOICE_CODECS.Contains( codec, StringComparer.OrdinalIgnoreCase ) )
			LogOnce( $"voices packed as {codec} are not supported" );
	}

	// takes in a line of chat
	private void ReadChat( BitReader reader )
	{
		var speaker = GetPlayer( reader.ReadByte() );
		var text = reader.ReadString().Trim();
		reader.ReadByte();
		OnChat?.Invoke( new ChatLine( speaker, text, reader.ReadByte() != 0, reader.ReadByte() != 0 ) );
	}

	// takes in text printed by the server's lua
	private void ReadText( BitReader reader )
	{
		var place = (TextPlace)reader.ReadByte();
		var text = reader.ReadString();

		for ( var i = 1; i <= TEXT_VALUES; i++ )
		{
			text = text.Replace( $"%s{i}", reader.ReadString() );
		}

		text = text.Trim();

		if ( place == TextPlace.Talk )
			OnChat?.Invoke( new ChatLine( null, text, false, false ) );
		else
			OnText?.Invoke( place, text );
	}

	// raises the pickup of weapons, which the server mentions before they exist here
	private void ShowNewWeapons()
	{
		foreach ( var handle in new_weapons.ToList() )
		{
			if ( Entities.FindHandle( handle ) is not { } weapon )
				continue;

			new_weapons.Remove( handle );
			OnPickup?.Invoke( new Pickup( PickupKind.Weapon, GetClassName( weapon ) ) );
		}
	}

	// takes in text to show somewhere on the screen
	private void ReadHudText( BitReader reader )
	{
		var channel = reader.ReadByte();
		var x = reader.ReadFloat();
		var y = reader.ReadFloat();
		var colour = reader.ReadBits( 32 );

		// a second colour and an effect for letters that appear one by one
		reader.Skip( 32 + 8 );

		var fade_in = reader.ReadFloat();
		var fade_out = reader.ReadFloat();
		var hold = reader.ReadFloat();
		reader.Skip( 32 );
		OnHudText?.Invoke( new HudText( channel, x, y, colour | 0xff000000, fade_in, fade_out, hold, reader.ReadString() ) );
	}

	// takes in where the player was hurt from
	private void ReadDamage( BitReader reader )
	{
		var amount = reader.ReadByte() + reader.ReadByte();
		reader.Skip( DAMAGE_TYPE_BITS );
		var origin = new Vector( reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat() );

		if ( amount > 0 && origin != Vector.Zero )
			OnDamage?.Invoke( origin );
	}

	// returns the player with this entity index, or null if there is none
	public PlayerInfo GetPlayer( int entity )
	{
		var players = FindTable( PLAYER_TABLE ).Entries;
		return entity >= 1 && entity <= players.Count && players[entity - 1].Data is { Length: > 0 } data ? PlayerInfo.Parse( data ) : null;
	}

	// returns the name behind the number of a lua message
	public string GetNetworkString( int id )
	{
		return GetSharedName( id );
	}

	// returns the number of a name the server's lua knows, or 0
	public int FindNetworkString( string name )
	{
		return FindTable( NAME_TABLE ).Find( name );
	}

	// handles one of gmod's own messages
	private void ReadGmod( BitReader reader )
	{
		var message = (GmodMessage)reader.ReadByte();

		switch ( message )
		{
			case GmodMessage.Net:
				OnNetMessage?.Invoke( reader );
				break;
			case GmodMessage.LuaFile:
				var path = FindTable( LUA_TABLE ).Entries[reader.ReadUShort()].Name;
				var script = reader.ReadBytes( reader.Remaining / 8 );
				Lua.Add( path, script );
				OnScript?.Invoke( script );
				break;
			case GmodMessage.LuaCommand:
				OnLuaCommand?.Invoke( reader.ReadString() );
				break;
			case GmodMessage.LuaRefresh:
				var changed = reader.ReadString();
				reader.Skip( LENGTH_BITS );
				Lua.Add( changed, reader.ReadBytes( reader.Remaining / 8 ) );
				OnLuaRefresh?.Invoke( changed );
				break;
			case GmodMessage.RequestLuaFiles:
				break;
			default:
				LogOnce( $"gmod message not supported: {message}" );
				break;
		}
	}

	// returns the table with this name, throwing if the server never made it
	private StringTable FindTable( string name )
	{
		foreach ( var table in tables )
		{
			if ( table.Name == name )
				return table;
		}

		throw new InvalidDataException( $"no string table {name}" );
	}

	// appends who the player is
	private void WriteClientInfo( BitWriter writer )
	{
		writer.WriteBits( (uint)ClientMessage.ClientInfo, MESSAGE_BITS );
		writer.WriteInt( server_count );
		writer.WriteInt( ClassTables.HASH );
		writer.WriteBit( false );
		writer.WriteInt( (int)ticket.SteamId );
		writer.WriteString( "" );
		writer.WriteBits( 0, CUSTOM_FILES );
	}

	// appends a request for every client side lua file that is not here yet, whose first table entry is the search paths
	private void WriteLuaRequest( BitWriter writer )
	{
		var files = FindTable( LUA_TABLE ).Entries;
		var wanted = Enumerable.Range( 1, Math.Max( files.Count - 1, 0 ) ).Where( i => !HasScript( files[i] ) ).ToList();
		OnStep?.Invoke( $"getting {wanted.Count} lua files" );
		writer.WriteBits( (uint)ClientMessage.Gmod, MESSAGE_BITS );
		writer.WriteBits( (uint)(8 + (wanted.Count + 1) * 16), GMOD_LENGTH_BITS );
		writer.WriteByte( (byte)GmodMessage.LuaFile );

		foreach ( var i in wanted )
		{
			writer.WriteUShort( (ushort)i );
		}

		writer.WriteUShort( 0 );
	}

	// takes a script from what earlier joins left, returning false if the server has to send it
	private bool HasScript( StringTable.Entry file )
	{
		if ( file.Data is not { Length: LuaFiles.HASH_BYTES } hash || FindScript( hash ) is not { } packed || !packed.AsSpan().StartsWith( hash ) )
			return false;

		try
		{
			Lua.Add( file.Name, packed );
			return true;
		}
		catch ( Exception error ) when ( error is InvalidDataException or IndexOutOfRangeException or ArgumentException )
		{
			OnLog?.Invoke( $"asking for {file.Name} again: {error.Message}" );
			return false;
		}
	}

	// appends how far this client has got
	private void WriteSignonState( BitWriter writer, SignonState state )
	{
		writer.WriteBits( (uint)ClientMessage.SignonState, MESSAGE_BITS );
		writer.WriteByte( (byte)state );
		writer.WriteInt( server_count );
	}

	// sends a packet with each new command, and otherwise only as often as the server needs one
	private void Update()
	{
		if ( State == SignonState.Full )
			Commands.Update( now, TickInterval, server_tick );

		if ( !Commands.HasNew && !channel.IsDue && now - last_sent < SEND_INTERVAL )
			return;

		last_sent = now;
		channel.Transmit( BuildUpdate() );
	}

	// returns the messages that go out every time, acknowledging the latest snapshot and moving the player
	private BitWriter BuildUpdate()
	{
		var writer = Begin( ClientMessage.Tick );
		writer.WriteInt( Entities.Tick );
		writer.WriteBits( 0, 32 );

		if ( State == SignonState.Full )
		{
			writer.WriteBits( (uint)ClientMessage.Move, MESSAGE_BITS );
			Commands.Write( writer );
			sent_commands.Enqueue( (channel.NextSequence, Commands.LastNumber) );
		}

		return writer;
	}

	// returns a writer holding a message's type
	private static BitWriter Begin( ClientMessage message )
	{
		var writer = new BitWriter();
		writer.WriteBits( (uint)message, MESSAGE_BITS );
		return writer;
	}

	// moves to a new state and logs it
	private void SetState( SignonState state )
	{
		State = state;
		OnLog?.Invoke( $"signon state {state}" );
	}

	// logs a message the first time it comes up
	private void LogOnce( string text )
	{
		if ( logged.Add( text ) )
			OnLog?.Invoke( text );
	}
}
