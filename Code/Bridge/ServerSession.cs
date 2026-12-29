using System;
using System.Threading.Tasks;
using Sandbox.UI;
using Sandbox.Utility;

// the gmod server being played on, controlled from the menu or the console
public static class ServerSession
{
	private const string MISSING_FILE = "gmod/missing.txt";
	private const int TICK_MS = 1;
	private const string PLAY_SCENE = "scenes/gmod.scene";
	private const string MENU_SCENE = "scenes/menu.scene";

	private static Scene scene;
	private static GameObject root;
	private static BridgeConnection current;
	private static ServerContent content;
	private static Task building;
	private static float map_progress;

	// the connection being played on, or null
	public static GameClient Client { get; private set; }

	// true from starting to join until the server is left
	public static bool IsBusy => current is not null;

	// the player's controls, or null until the world is shown
	public static PlayerControl Player { get; private set; }

	// the server's own scripts, or null until they are here
	public static LuaView Lua { get; private set; }

	// the server that is or was joined last
	public static string Address { get; private set; } = "";
	private static string password = "";

	// what the player's own server was started with, or null on someone else's
	private static HostSettings hosted;
	public static bool IsHost => hosted is not null;

	// what is happening while joining, or why the last server was left
	public static string Status { get; private set; } = "";

	// how much of joining is done, from 0 to 1
	public static float Progress => Client switch
	{
		null => 0,
		_ when building is not null => 0.5f + map_progress / 2,
		{ State: SignonState.New } client => 0.1f + client.DownloadShare * 0.3f,
		{ State: > SignonState.New } => 0.45f,
		_ => 0.05f
	};

	// raised with each line of chat
	public static event Action<ChatLine> OnChat;

	// raised with each death everyone is told about
	public static event Action<DeathNotice> OnDeath;

	// raised with each thing the player picks up
	public static event Action<Pickup> OnPickup;

	// raised with each line scripts add to the chat
	public static event Action<IReadOnlyList<ChatPiece>> OnChatText;

	// raised when lua has the player start typing, for their team or everyone, or stop
	public static event Action<bool> OnOpenChat;
	public static event Action OnCloseChat;

	// raised with where damage to the player came from
	public static event Action<Vector3> OnDamage;

	// joins a server given as host:port and stays until either side leaves
	[ConCmd( "gmod_connect" )]
	public static Task Connect( string address, string password = "" )
	{
		return Play( address, password, null );
	}

	// starts the player's own server and joins it, stopping it once it is left
	public static Task Host( HostSettings settings )
	{
		return Play( settings.Name, settings.Password, settings );
	}

	private static async Task Play( string address, string password, HostSettings own )
	{
		Disconnect();
		OpenScene( PLAY_SCENE );
		using var bridge = new BridgeConnection();
		current = bridge;
		scene = Game.ActiveScene;
		Address = address;
		ServerSession.password = password;
		hosted = own;

		try
		{
			SetStatus( "looking for the bridge" );
			await bridge.Connect( PairingCode.Load() );

			if ( own is not null )
			{
				SetStatus( "starting your server" );
				Address = address = await OwnServer.Start( bridge, own );
			}

			SetStatus( $"connecting to {address}" );
			await bridge.Open( address );

			if ( own is not null )
				await OwnServer.WaitUntilUp( bridge, () => current == bridge );

			await InstalledGmod.Open();
			await InstalledPackages.Open();
			var version = await GetVersion( bridge );

			if ( GameClient.IsTooOld( GameClient.ReadBuild( version ) ) )
			{
				if ( current == bridge )
					SetStatus( $"this server runs garry's mod from {version}, which is too old to join" );

				return;
			}

			var ticket = await bridge.GetTicket();
			var cache = new DownloadCache( address );

			if ( current != bridge )
				return;

			content = MakeContent( cache );
			var downloads = new ServerDownloads( bridge, cache, SetStatus );
			GameClient client = null;
			client = new GameClient( datagram => _ = bridge.Send( datagram ), ticket, version )
			{
				Password = password,
				HasFile = name => content.Files.Contains( name ),
				FindScript = ScriptCache.Find,
				FetchFile = name => downloads.Fetch( name, content.Files, client )
			};
			client.UserInfo["name"] = Steam.PersonaName;
			client.UserInfo[PlayerSettings.FIELD_OF_VIEW] = $"{PlayerSettings.FieldOfView}";
			client.OnFile += cache.Save;
			client.OnScript += ScriptCache.Save;
			client.OnMapLeft += () =>
			{
				ClearWorld();
				content = MakeContent( cache );
			};
			client.OnLog += Log.Info;
			client.OnStep += SetStatus;
			client.OnDamage += origin => OnDamage?.Invoke( origin );
			client.OnText += ShowText;
			client.OnSpawning += () => StartLua( client, downloads, address );
			bridge.OnDatagram += client.Receive;
			Client = client;

			while ( client.State != SignonState.None && current == bridge )
			{
				if ( !bridge.IsConnected )
					throw new InvalidOperationException( "the bridge was closed" );

				client.Tick( RealTime.NowDouble );

				if ( client.State == SignonState.Full )
					building ??= ShowWorld( client, address );

				await GameTask.DelayRealtime( TICK_MS );
			}

			if ( current == bridge )
				SetStatus( Refusal.Describe( client.DisconnectReason ) );
		}
		catch ( Exception ) when ( current != bridge )
		{
			// the player left while something was still waited for
		}
		catch ( Exception error )
		{
			SetStatus( $"could not play on {address}: {error.Message}" );
			Log.Warning( error, Status );
		}
		finally
		{
			if ( current == bridge )
				Clear();
		}
	}

	// runs everything the server sent, whose messages may arrive before the world is shown
	private static void StartLua( GameClient client, ServerDownloads downloads, string address )
	{
		root = new GameObject( true, "gmod world" );
		Lua = root.AddComponent<LuaView>();
		Lua.OnChat += line => OnChat?.Invoke( line );
		Lua.OnChatText += pieces => OnChatText?.Invoke( pieces );
		Lua.OnOpenChat += is_team => OnOpenChat?.Invoke( is_team );
		Lua.OnCloseChat += () => OnCloseChat?.Invoke();
		Lua.OnDeath += death => OnDeath?.Invoke( death );
		Lua.OnPickup += pickup => OnPickup?.Invoke( pickup );
		SetStatus( "starting the server's lua" );
		Lua.Begin( client, content, downloads, address );
	}

	// builds the server's map and hands the player control
	private static async Task ShowWorld( GameClient client, string address )
	{
		var path = client.MapPath;
		var target = root;

		if ( !content.Files.Contains( path ) )
		{
			client.Disconnect( $"the server cannot send {path}, and no server before it did. a server that can is needed once, or an installed garry's mod" );
			return;
		}

		try
		{
			SetStatus( "building the map" );
			var map = await MapView.Load( content.Files.Read( path ), content, target, share => ShowProgress( target, share ) );

			if ( root != target )
				return;

			Player = AddPlayer( target, client, map );
			KnownServers.AddPlayed( address, LuaText.FromBytes( client.ServerName ) );
		}
		catch ( Exception error )
		{
			if ( root != target )
				return;

			Log.Warning( error );
			client.Disconnect( $"could not show {path}: {error.Message}" );
		}
	}

	// notes how much of the map is built, throwing if it is not wanted any more
	private static void ShowProgress( GameObject target, float share )
	{
		if ( root != target )
			throw new OperationCanceledException( "the server was left while its map was being built" );

		map_progress = share;
	}

	// adds everything that shows the world and controls the player
	private static PlayerControl AddPlayer( GameObject target, GameClient client, MapView map )
	{
		var world = new GameObject( target, true, "entities" ).AddComponent<WorldView>();
		world.Client = client;
		world.Map = map;
		map.FollowPatterns( world.Client.GetLightPattern );
		world.Content = content;

		var player = new GameObject( target, true, "player" ).AddComponent<PlayerControl>();
		player.World = world;

		var view = new GameObject( target, true, "view weapon" ).AddComponent<ViewWeapon>();
		view.Player = player;

		var beam = new GameObject( target, true, "physgun beam" ).AddComponent<PhysgunBeam>();
		beam.View = view;
		beam.Player = player;

		var eyes = new GameObject( target, true, "eyes" ).AddComponent<EyeAdaptation>();
		eyes.World = world;

		var sky = new GameObject( target, true, "sky" ).AddComponent<SkyView>();
		sky.World = world;

		var sounds = new GameObject( target, true, "sounds" ).AddComponent<SoundView>();
		sounds.World = world;

		sounds.AddComponent<SoundscapeView>().World = world;

		var steps = sounds.AddComponent<OwnSteps>();
		steps.Player = player;
		steps.Sounds = sounds;

		var effects = new GameObject( target, true, "effects" ).AddComponent<EffectView>();
		effects.Player = player;
		effects.Sounds = sounds;

		var voices = new GameObject( target, true, "voices" ).AddComponent<VoiceView>();
		voices.Player = player;
		voices.Bridge = current;

		var actions = new GameObject( target, true, "actions" ).AddComponent<ActionView>();
		actions.Player = player;
		actions.Effects = effects;
		view.Actions = actions;

		var screen = new ScreenEffects();
		client.OnShake += screen.Add;
		client.OnFade += screen.Add;
		client.OnHudText += screen.Add;

		var captions = new GameObject( target, true, "captions" ).AddComponent<Captions>();
		captions.World = world;

		player.Effects = screen;
		player.Captions = captions;
		player.ViewWeapon = view;
		player.Beam = beam;
		player.Lua = Lua;
		Lua.Show( player, sounds, effects );
		return player;
	}

	// returns the server's game version, assuming ours if the server hides its info
	private static async Task<string> GetVersion( BridgeConnection bridge )
	{
		try
		{
			return (await ServerQuery.GetInfo( bridge )).Version;
		}
		catch ( TimeoutException )
		{
			SetStatus( $"no answer to the info query, joining as {GameClient.GAME_VERSION}" );
			return GameClient.GAME_VERSION;
		}
	}

	// shows text the server printed, or logs it if it is not meant for the screen
	private static void ShowText( TextPlace place, string text )
	{
		if ( place == TextPlace.Center && Player.IsValid() )
			Player.Effects.Add( HudText.InCenter( text ) );
		else
			Log.Info( text );
	}

	// shows and logs what is happening
	private static void SetStatus( string text )
	{
		Status = text;
		Log.Info( text );
	}

	// runs a command on the server as the player
	[ConCmd( "gmod_cmd" )]
	public static void Run( string command )
	{
		if ( Client is { State: SignonState.Full } )
			Client.SendCommand( command );
	}

	// says something in the server's chat, to everyone or only the player's team
	[ConCmd( "gmod_say" )]
	public static void Say( string text, bool is_team = false )
	{
		Run( $"{(is_team ? "say_team" : "say")} {text}" );
	}

	// writes the addresses of gmod's functions that do not work here to a file, for the report on them
	[ConCmd( "gmod_missing" )]
	public static void ListMissing()
	{
		if ( Player?.World?.Lua is not { } lua )
			return;

		FileSystem.Data.WriteAllText( MISSING_FILE, string.Join( '\n', lua.Api.Missing ) );
		Log.Info( $"wrote {FileSystem.Data.GetFullPath( MISSING_FILE )}" );
	}

	// joins the last server again
	[ConCmd( "gmod_retry" )]
	public static void Retry()
	{
		if ( hosted is not null )
			_ = Host( hosted );
		else if ( Address.Length > 0 )
			_ = Connect( Address, password );
	}

	// goes back to the main menu once there is no server
	public static void OpenMenu()
	{
		OpenScene( MENU_SCENE );
	}

	// changes to a scene, unless it is the one that is open
	private static void OpenScene( string path )
	{
		var options = new SceneLoadOptions { ShowLoadingScreen = false };

		if ( Game.ActiveScene.Source?.ResourcePath != path && options.SetScene( path ) )
			Game.ActiveScene.Load( options );
	}

	// leaves the current server, or stops joining it
	[ConCmd( "gmod_disconnect" )]
	public static void Disconnect()
	{
		if ( Client is not null && Client.State != SignonState.None )
			Client.Disconnect( "Disconnect by user." );

		Status = "";
		Clear();
	}

	// leaves the server if it is being played on in a scene that is going away, which would keep all of it in memory
	public static void Leave( Scene closing )
	{
		if ( scene == closing )
			Disconnect();
	}

	// returns what a map can use, starting with what the server sent before
	private static ServerContent MakeContent( DownloadCache cache )
	{
		var made = new ServerContent();
		made.Files.Add( cache );
		made.Files.Add( InstalledPackages.Files );
		return made;
	}

	// removes the map and everything on it
	private static void ClearWorld()
	{
		root?.Destroy();
		root = null;
		content?.Files.Dispose();
		content = null;
		building = null;
		map_progress = 0;
		Player = null;
		Lua = null;
	}

	// forgets the server and removes its world
	private static void Clear()
	{
		ClearWorld();

		if ( IsHost )
			current?.StopHost();

		current?.Dispose();
		InstalledPackages.Close();
		current = null;
		Client = null;
		scene = null;
		JoinOffer.Clear();
	}
}
