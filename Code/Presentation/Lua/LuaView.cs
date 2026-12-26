using System;
using System.IO;
using Sandbox.UI;
using Vector = System.Numerics.Vector3;

// runs gmod's lua alongside the world, showing what it draws and letting it decide what gmod lets it
public sealed class LuaView : Component, IHudEvents
{
	private const float SAVE_SECONDS = 10;
	private const float NEAR = 3;
	private const float FAR = 28378;
	private const string DATA = "gmod/data";
	private const string DUPES = "lua/dupes.txt";
	private const string DUPES_TAB = "#spawnmenu.category.dupes";
	private const string BASE = "base";
	private const string SANDBOX = "sandbox";
	private const int LAYER_BEHIND = -10;
	private const int LAYER_FRONT = 200;

	// what lua calls the parts of the hud that gmod's engine draws
	private static readonly (string Name, HudElement Element)[] ENGINE_PARTS =
	{
		("CHudHealth", HudElement.Vitals),
		("CHudAmmo", HudElement.Ammo),
		("CHudWeaponSelection", HudElement.Inventory),
		("CHudCrosshair", HudElement.Crosshair),
		("CHudChat", HudElement.Chat)
	};

	// functions of the base gamemode that draw what the game draws itself, unless a gamemode has its own
	private static readonly (string Name, HudElement Element)[] LUA_PARTS =
	{
		("HUDDrawPickupHistory", HudElement.Pickups),
		("DrawDeathNotice", HudElement.KillFeed)
	};

	// what goes when the player turns the hud off
	private const HudElement WITHOUT_HUD = HudElement.Vitals | HudElement.Ammo | HudElement.Inventory | HudElement.KillFeed | HudElement.Crosshair | HudElement.Pickups;

	private readonly Dictionary<string, int> last_calls = new();
	private readonly HashSet<string> open = new();

	// gmod's own context menu, or null if the gamemode has none
	private LuaPanel ContextPanel => Lua.Runtime.Globals["g_ContextMenu"].Reference is LuaPanel { IsRemoved: false } panel ? panel : null;
	private Studios studios;
	private WorldViews views;
	private ScreenPasses passes;
	private LuaStage stage;
	private PaintList behind;
	private PaintList front;

	// what scripts that read the screen get
	private Texture picture;

	private RealTimeSince since_save;
	private bool has_started;

	// what the server told scripts before the world was there, which gmod's only hear of after it is
	private readonly Queue<Action> early = new();

	// what it told them before the player was in, which gmod's hear of just before it is
	private readonly Queue<Action> joining = new();

	public ClientLua Lua { get; private set; }

	// what the settings scripts made look like
	public PaintList Controls { get; private set; }

	private GameClient Client => Lua.Client;
	private PlayerControl player;
	private PlayerScreen screen;
	private LuaImages images;
	private PlayerButtons held;

	// raised with chat that no script shows itself
	public event Action<ChatLine> OnChat;
	public event Action<IReadOnlyList<ChatPiece>> OnChatText;
	public event Action<bool> OnOpenChat;
	public event Action OnCloseChat;
	public event Action<DeathNotice> OnDeath;
	public event Action<Pickup> OnPickup;
	public event Action OnDupesChanged;

	// runs every script the server sent
	public void Begin( GameClient client, ServerContent content, ServerDownloads downloads, string address )
	{
		images = new LuaImages { Content = content, Pictures = new ModelPictures( content ) };
		content.Materials.FindStock = images.FindStock;
		screen = new PlayerScreen( images, this );
		screen.OnChat += pieces => OnChatText?.Invoke( pieces );
		screen.OnChat += pieces => ConsoleLog.Add( string.Concat( pieces.Select( piece => piece.Text ) ) );
		OnChat += line => ConsoleLog.Add( line.Player is null ? line.Text : $"{line.Player.Name}: {line.Text}" );
		screen.OnOpenChat += is_team => OnOpenChat?.Invoke( is_team );
		screen.OnCloseChat += () => OnCloseChat?.Invoke();

		Lua = new ClientLua( client, new DiskFolder( DATA ), new DiskFolder( PlayerSettings.FOLDER ) )
		{
			Saved = PlayerSettings.Saved,
			Files = content.Files,
			Address = address,
			Screen = screen,
			Fetch = WebFetch.Send,
			FetchAddon = id => downloads.GetAddon( id )
		};
		images.Lua = Lua;
		Lua.OnPrint += text => Tell( LuaText.FromBytes( text ), false );
		Lua.OnWarning += text => Tell( LuaText.FromBytes( text ), true );
		studios = new Studios( images );
		views = new WorldViews( GameObject );
		behind = AddLayer( images, LAYER_BEHIND, false );
		front = AddLayer( images, LAYER_FRONT, true );
		Controls = new PaintList( images, studios, views );
		passes = Scene.Camera.AddComponent<ScreenPasses>( false );
		passes.Images = images;
		passes.List = behind;
		passes.Enabled = true;

		client.Commands.Change = ChangeCommand;
		client.OnPickup += TellPickup;
		client.OnChat += TellChat;
		client.OnText += TellConsole;
		client.OnNetMessage += ReadNet;
		client.OnLuaCommand += RunCommand;
		client.OnLuaRefresh += Lua.Reload;
		client.OnConsoleCommand += RunConsole;
		client.OnLuaUserMessage += ReadMessage;
		client.Events.OnEvent += TellEvent;

		ReplaceInterface();
		Lua.AddData( name => FileSystem.Mounted.ReadAllText( $"lua/{name}" ) );
		Lua.Start( client.Gamemode );
		Lua.RunText( FileSystem.Mounted.ReadAllText( DUPES ), DUPES );
	}

	// adds what the server prints to the console in the menu
	private static void TellConsole( TextPlace place, string text )
	{
		if ( place == TextPlace.Console )
			ConsoleLog.Add( text );
	}

	// prints a line to s&box's console and the one in the menu
	private static void Tell( string text, bool is_warning )
	{
		ConsoleLog.Add( text, is_warning );

		if ( is_warning )
			Log.Warning( text );
		else
			Log.Info( text );
	}

	// opens the spawn menu at the player's duplications, listing them again
	public void ShowDupes()
	{
		OnDupesChanged?.Invoke();
		Scene.Get<SpawnMenuHost>().ShowPage<DupesPage>();
	}

	// lets scripts reach the world, once it is there
	public void Show( PlayerControl player, SoundView sounds, EffectView effects )
	{
		this.player = player;
		images.World = player.World;
		player.World.Lua = Lua;
		player.World.Images = images;
		screen.Effects = player.Effects;
		stage = new LuaStage( new GameObject( GameObject, true, "lua models" ), images ) { World = player.World, ViewWeapon = player.ViewWeapon };
		Lua.World = new ShownWorld( player, sounds, effects ) { Models = stage.Models };
		EngineCommands.Add( Lua.ConVars, sounds, effects, player.AddComponent<Hearing>( false ), Hold );
	}

	protected override void OnDestroy()
	{
		if ( Lua is null )
			return;

		Client.Commands.Change = null;
		Client.OnPickup -= TellPickup;
		Client.OnChat -= TellChat;
		Client.OnText -= TellConsole;
		Client.OnNetMessage -= ReadNet;
		Client.OnLuaCommand -= RunCommand;
		Client.OnLuaRefresh -= Lua.Reload;
		Client.OnConsoleCommand -= RunConsole;
		Client.OnLuaUserMessage -= ReadMessage;
		Client.Events.OnEvent -= TellEvent;
		Lua.Stop();
		stage?.Delete();
		studios.Delete();
		views.Delete();
		picture?.Dispose();
		images.Pictures.Delete();
		behind.Delete();
		front.Delete();
		Controls.Delete();

		if ( passes.IsValid() )
			passes.Destroy();

		(Lua, stage, images, player) = (null, null, null, null);
	}

	protected override void OnUpdate()
	{
		if ( player is null || Client.Player is null )
			return;

		screen.IsCursorShown = Lua.Panels.WantsMouse || SpawnMenuHost.IsOpen;

		if ( !has_started )
		{
			has_started = true;
			Lua.Entities.Update();
			RunAll( joining );
			Lua.RunHook( "InitPostEntity" );
		}

		if ( Input.Pressed( "Score" ) && !Blocks( "Score" ) )
			Lua.RunHook( "ScoreboardShow" );
		else if ( Input.Released( "Score" ) )
			Lua.RunHook( "ScoreboardHide" );

		Lua.Think( player.World.Now, Time.Delta );

		// scripts expect to have thought once before anyone tells them something
		RunAll( early );

		if ( since_save < SAVE_SECONDS )
			return;

		since_save = 0;
		Lua.Sql.Save();
	}

	// lets lua draw the frame, once the camera is where it will be
	public void Draw()
	{
		if ( !has_started )
			return;

		behind.Reset();
		front.Reset();
		Controls.Reset();
		studios.Reset();
		views.Reset();
		stage.Reset();
		Lua.DrawWorld( stage, behind );
		Lua.DrawHud( behind );
		Lua.DrawPanels( front );
		Lua.DrawControls( Controls );
		stage.Finish();
		studios.Render();
		views.Render();
		images.Pictures.Update();
		behind.Finish();
		front.Finish();
		Controls.Finish();
	}

	// finishes what lua drew on textures so far, for reading them in the same frame
	public void PaintNow()
	{
		studios.Render();
		views.Render();
		behind.PaintTargets();
		front.PaintTargets();
		Controls.PaintTargets();
	}

	// returns the world with what lua drew over it so far
	public Texture TakePicture()
	{
		var area = new Rect( 0, 0, screen.Width, screen.Height );

		if ( picture?.Size != area.Size )
		{
			picture?.Dispose();
			picture = Texture.CreateRenderTarget().WithSize( area.Size ).WithFormat( ImageFormat.RGBA8888 ).Create();
		}

		var world = views.Take( Lua.Stage.GetEyes() );
		PaintNow();

		using ( var painter = Painter.Begin( picture ) )
		{
			painter.Clear( Color.Black );

			if ( world is not null )
				painter.Texture( world, area, Color.White );
		}

		behind.PaintScreenOn( picture );
		front.PaintScreenOn( picture );
		return picture;
	}

	// puts the settings scripts made at a part of the screen, or hides them
	public void PlaceControls( Rect? area )
	{
		Lua.Controls.Place( area is { } place ? new ScreenRect( place.Left, place.Top, place.Width, place.Height ) : null );
	}

	// returns the picture an addon has for something in the spawn menu, or else one of its model if that is wanted, or null
	public Texture FindPicture( SpawnItem item, bool with_model )
	{
		var old = $"vgui/{Path.ChangeExtension( item.Image, null )}";
		var name = new[] { item.Image, $"{item.Image}.vmt", $"{old}.vmt" }.FirstOrDefault( path => item.Image != "" && Lua.Files.Contains( $"materials/{path}" ) );

		if ( name is not null && Lua.Materials.Find( name ).Texture is { IsMissing: false } texture )
			return images.Find( texture );

		if ( !with_model )
			return null;

		return item.Model != "" ? images.Pictures.Find( item.Model.ToLowerInvariant() ) : images.Find( Lua.Materials.Find( item.Image ).Texture );
	}

	// returns where the player looks after moving the mouse if lua has a way of its own for that, or null
	public Angles? ApplyMouse( Angles look, Vector2 mouse )
	{
		if ( !has_started || mouse.IsNearZeroLength )
			return null;

		return RecordApi.ApplyMouse( Lua, new UserCommand { Pitch = look.pitch, Yaw = look.yaw }, mouse.x, mouse.y ) is { } angles ? new Angles( angles.X, angles.Y, 0 ) : null;
	}

	// returns where lua wants the camera, given where it would be
	public (Vector3 Position, Angles Angles, float FieldOfView) GetView( Vector3 position, Angles angles, float field_of_view )
	{
		if ( !has_started )
			return (position, angles, field_of_view);

		var view = Lua.GetView( new Viewpoint( position, new Vector( angles.pitch, angles.yaw, angles.roll ), field_of_view, false ), NEAR, FAR );
		player.World.ShowsPlayer = view.ShowsPlayer || SpectatorCamera.FindCamera( player.World ) is not null;
		return (view.Position, new Angles( view.Angles.X, view.Angles.Y, view.Angles.Z ), view.FieldOfView);
	}

	// returns how much of the usual the mouse turns the player
	public float GetSensitivity()
	{
		return has_started ? Lua.GetSensitivity() : 1;
	}

	// returns true if lua keeps one of the game's inputs from doing anything
	public bool Blocks( string action )
	{
		return PlayerScreen.FindCommand( action ) is { } command && Lua.RunHook( "PlayerBindPress", Lua.LocalPlayer, command, true, PlayerScreen.FindButton( screen.FindBinding( command ) ?? "" ) ).IsTrue;
	}

	// tells lua a menu key went down, returning true if it is the game's own menu that should open
	public bool OpenMenu( bool is_context )
	{
		var name = is_context ? "ContextMenu" : "SpawnMenu";
		open.Remove( name );

		if ( Blocks( is_context ? "ContextMenu" : "Menu" ) )
			return false;

		Lua.ConVars.Run( is_context ? "+menu_context" : "+menu" );
		return open.Contains( name );
	}

	// returns false if lua does not want the player to get to the game's own menu
	public bool AllowsPauseMenu()
	{
		return Lua.RunHook( "OnPauseMenuShow" ) is { IsNil: true } or { IsTrue: true };
	}

	public void CloseMenu( bool is_context )
	{
		Lua.ConVars.Run( is_context ? "-menu_context" : "-menu" );
	}

	// puts the game's own interface in place of what gmod's gamemodes draw, before they are loaded
	private void ReplaceInterface()
	{
		foreach ( var (name, _) in LUA_PARTS )
		{
			Lua.Replace( $"{BASE}:{name}", _ => last_calls[name] = Lua.FrameNumber );
		}

		Lua.Replace( $"{BASE}:ScoreboardShow", _ => open.Add( "Scoreboard" ) );
		Lua.Replace( $"{BASE}:ScoreboardHide", _ => open.Remove( "Scoreboard" ) );
		Lua.Replace( $"{BASE}:HUDWeaponPickedUp", call => OnPickup?.Invoke( new Pickup( PickupKind.Weapon, call[2].Reference is LuaEntity weapon ? weapon.ClassName : "" ) ) );
		Lua.Replace( $"{BASE}:HUDAmmoPickedUp", call => OnPickup?.Invoke( new Pickup( PickupKind.Ammo, call.String( 2 ), call.Integer( 3 ) ) ) );
		Lua.Replace( $"{BASE}:HUDItemPickedUp", call => OnPickup?.Invoke( new Pickup( PickupKind.Item, call.String( 2 ) ) ) );
		Lua.Replace( $"{BASE}:AddDeathNotice", ShowDeath );
		Lua.Replace( $"{BASE}:OnPlayerChat", ShowChat );
		Lua.Replace( $"{SANDBOX}:OnSpawnMenuOpen", _ => OpenOwn( "SpawnMenu" ) );
		Lua.Replace( $"{SANDBOX}:OnSpawnMenuClose", _ => Lua.RunHook( "SpawnMenuClosed" ) );
		Lua.Replace( $"{SANDBOX}:OnContextMenuOpen", _ => OpenOwn( "ContextMenu", ShowContextPanel ) );
		Lua.Replace( $"{SANDBOX}:OnContextMenuClose", _ =>
		{
			if ( ContextPanel is { } panel )
				Lua.Panels.CallMethod( panel, "Close" );

			Lua.RunHook( "ContextMenuClosed" );
		} );
		Lua.Replace( "spawnmenu.SwitchCreationTab", call =>
		{
			if ( call.String( 1 ) == DUPES_TAB )
				ShowDupes();
		} );
	}

	// hides what lua does not want to be seen, or shows in its own way
	void IHudEvents.OnHudVisibility( ref HudElement hidden )
	{
		if ( !has_started )
			return;

		foreach ( var (name, element) in ENGINE_PARTS )
		{
			if ( Lua.RunHook( "HUDShouldDraw", name ) is { IsNil: false, IsTrue: false } )
				hidden |= element;
		}

		if ( Lua.Weapon.HidesCrosshair )
			hidden |= HudElement.Crosshair;

		if ( Lua.Weapon.Scripted?.Table["DrawAmmo"] is { IsNil: false, IsTrue: false } )
			hidden |= HudElement.Ammo;

		foreach ( var (name, element) in LUA_PARTS )
		{
			if ( Lua.FrameNumber - last_calls.GetValueOrDefault( name, int.MinValue / 2 ) > 1 )
				hidden |= element;
		}

		if ( !open.Contains( "Scoreboard" ) )
			hidden |= HudElement.Scoreboard;

		if ( !Lua.ShowsHud )
			hidden |= WITHOUT_HUD;
	}

	private UserCommand ChangeCommand( UserCommand command )
	{
		var changed = RecordApi.Change( Lua, command with { Buttons = command.Buttons | held } );

		if ( player is not null && (changed.Pitch != command.Pitch || changed.Yaw != command.Yaw) )
			player.SetLook( changed.Pitch, changed.Yaw );

		return changed;
	}

	// keeps a button down for scripts until they let go of it
	private void Hold( PlayerButtons button, bool is_down )
	{
		held = is_down ? held | button : held & ~button;
	}

	// does something once scripts know the world is there
	private void OnceStarted( Action action )
	{
		if ( has_started )
			action();
		else
			(Client.State == SignonState.Full ? early : joining).Enqueue( action );
	}

	// does everything that waited, in order
	private static void RunAll( Queue<Action> waiting )
	{
		while ( waiting.TryDequeue( out var action ) )
		{
			action();
		}
	}

	private void ReadNet( BitReader message )
	{
		OnceStarted( () => Lua.Net.Receive( message ) );
	}

	private void RunCommand( string text )
	{
		OnceStarted( () => Lua.RunText( LuaText.ToBytes( text ), "LuaCmd" ) );
	}

	private void RunConsole( string line )
	{
		OnceStarted( () => Lua.ConVars.Run( line ) );
	}

	private void ReadMessage( BitReader message )
	{
		OnceStarted( () => UserMessageApi.Receive( Lua, message ) );
	}

	private void TellEvent( string name, IReadOnlyDictionary<string, object> values )
	{
		OnceStarted( () => GameEventApi.Tell( Lua, name, values ) );
	}

	// opens one of the game's own menus, if scripts let it
	private void OpenOwn( string name, Action show = null )
	{
		if ( !Lua.RunHook( $"{name}Open" ).IsTrue )
			return;

		open.Add( name );
		show?.Invoke();
		Lua.RunHook( $"{name}Opened" );
	}

	// shows gmod's menu bar and desktop icons, without the tool settings that the game shows in its own way
	private void ShowContextPanel()
	{
		if ( ContextPanel is not { } panel )
			return;

		Lua.Panels.CallMethod( panel, "MakePopup" );
		Lua.Panels.CallMethod( panel, "SetKeyboardInputEnabled", LuaValue.False );
		Lua.Panels.CallMethod( panel, "SetVisible", LuaValue.True );

		if ( panel.Table["Canvas"].Reference is LuaPanel settings )
			settings.IsVisible = false;

		Lua.CallLibrary( "menubar", "ParentTo", panel );
	}

	private void ShowDeath( LuaCall call )
	{
		string Read( int index )
		{
			return call[index].String is { } text ? DeathNotice.GetTitle( Lua.ReadText( text.Text ) ) : "";
		}

		var (attacker, victim) = (Read( 2 ), Read( 5 ));
		OnDeath?.Invoke( new DeathNotice( attacker, call[4].String?.Text ?? "", victim )
		{
			IsAttackerNpc = call.Integer( 3, 0 ) < 0,
			IsVictimNpc = call.Integer( 6, 0 ) < 0,
			IsMine = attacker.Length > 0 && attacker == Client.GetPlayer( Client.PlayerIndex )?.Name
		} );
	}

	private void ShowChat( LuaCall call )
	{
		var player = call[2].Reference is LuaEntity { IsValid: true } speaker ? Client.GetPlayer( speaker.Index ) : null;
		OnChat?.Invoke( new ChatLine( player, LuaText.FromBytes( call.String( 3 ) ), call[4].IsTrue, call[5].IsTrue ) );
	}

	// passes on chat the way gmod's engine does, which lua then shows
	private void TellChat( ChatLine line )
	{
		if ( line.Player is null )
		{
			if ( !Lua.RunHook( "ChatText", 0, "", LuaText.ToBytes( line.Text ), "none" ).IsTrue )
				OnChat?.Invoke( line );

			return;
		}

		var speaker = Lua.Entities.Find( Client.Entities.All.FirstOrDefault( entity => Client.GetPlayer( entity.Index ) == line.Player ) );
		Lua.RunHook( "OnPlayerChat", speaker, LuaText.ToBytes( line.Text ), line.IsTeam, line.IsDead );
	}

	private void TellPickup( Pickup pickup )
	{
		switch ( pickup.Kind )
		{
			case PickupKind.Weapon:
				if ( player?.GetWeapons().Find( weapon => Client.GetClassName( weapon ) == pickup.Name ) is { } weapon )
					Lua.RunHook( "HUDWeaponPickedUp", Lua.Entities.Find( weapon ) );
				else
					OnPickup?.Invoke( pickup );

				break;
			case PickupKind.Ammo:
				Lua.RunHook( "HUDAmmoPickedUp", pickup.Name, pickup.Amount );
				break;
			default:
				Lua.RunHook( "HUDItemPickedUp", pickup.Name );
				break;
		}
	}

	// adds a screen of its own for lua, so that it can count in real pixels
	private PaintList AddLayer( LuaImages images, int order, bool takes_input )
	{
		var target = new GameObject( GameObject, true, takes_input ? "lua panels" : "lua hud" );
		var screen = target.AddComponent<ScreenPanel>();
		screen.AutoScreenScale = false;
		screen.Scale = 1;
		screen.ZIndex = order;

		var list = new PaintList( images, studios, views );
		var layer = target.AddComponent<LuaLayer>();
		layer.Panels = takes_input ? Lua.Panels : null;
		layer.List = list;
		return list;
	}
}
