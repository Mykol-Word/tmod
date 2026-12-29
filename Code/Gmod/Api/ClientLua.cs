using System;
using System.IO;
using System.Threading.Tasks;
using Vector = System.Numerics.Vector3;

// gmod's client side lua on one server: everything it can call, and what calls it
public sealed class ClientLua
{
	private const string BASE_GAMEMODE = "base";
	private const string GLOBAL = "Global.";
	private const string SCREEN_EFFECTS = "postprocess";
	private const string PHRASE_FOLDER = "resource/localization/en";
	private const int DUCKING = 2;
	private const int THROUGH_EYES = 4;
	private const int FOLLOW_BONE = 128;
	private const int LAST_BUTTON = 113;
	private const double DOUBLE_PRESS = 0.3;
	private const double REPEAT_SECONDS = 10;
	private const int MAX_REPEATS = 512;
	private const float SOURCE_ASPECT = 4f / 3f;

	// the folders of what is made of scripts, the global their scripts fill in and the library that keeps them
	private static readonly (string Folder, string Global, string Library)[] SCRIPTED = [("weapons", "SWEP", "weapons"), ("entities", "ENT", "scripted_ents"), ("effects", "EFFECT", "effects")];

	private readonly WorldPainter painter;
	private readonly Stack<string> loading = new();
	private readonly HashSet<string> used_scripts = new( StringComparer.OrdinalIgnoreCase );
	private readonly Queue<Action> waiting = new();

	// how often errors came up since they were last told, and until when they are only counted
	private readonly Dictionary<string, (int Count, double Until)> repeats = new();
	private readonly Dictionary<string, Action<LuaCall>> replacements = new();
	private HashSet<int> down = new();
	private HashSet<int> last_down = new();

	// the buttons whose last hook said that they went down
	private readonly HashSet<int> told = new();

	// the buttons that went down twice in a row in this frame, and when each was last pressed
	private readonly HashSet<int> twice = new();
	private readonly Dictionary<int, double> presses = new();

	public LuaRuntime Runtime { get; }

	// false if the player turned everything off that is drawn over the world
	public bool ShowsHud => ConVars.GetNumber( "cl_drawhud" ) != 0;
	public LuaApi Api { get; }
	public LuaScripts Scripts { get; }
	public GameClient Client { get; }
	public ConVars ConVars { get; }
	public LuaTimers Timers { get; }
	public NetApi Net { get; }
	public SqlApi Sql { get; }
	public SoundApi Sounds { get; }
	public EffectApi Effects { get; }
	public ParticleApi Particles { get; }
	public ParticleSystemApi ParticleSystems { get; }
	public LightApi Lights { get; }
	public RenderApi Render { get; }
	public FogApi Fog { get; }
	public BeamApi Beams { get; }
	public RopeApi Ropes { get; }
	public AddonApi Addons { get; }
	public EngineEntities EngineEntities { get; }
	public OverlayApi Overlay { get; }

	// the weapon in the player's hand
	public WeaponRunner Weapon { get; }

	// everything the server and its addons provide
	public ContentFiles Files { get; init; } = new();

	// where lua keeps the files it writes
	public IDataFolder Data { get; }

	// what reaches web servers
	public Func<WebRequest, Task<WebAnswer>> Fetch { get; init; } = _ => Task.FromResult( new WebAnswer( 0, [], new Dictionary<string, string>(), "there is no web access" ) );

	// what gets addons from the workshop
	public Func<ulong, Task<GmaArchive>> FetchAddon { get; init; } = _ => throw new InvalidOperationException( "there is no workshop access" );

	// what lua set for the whole server, over what the server says
	public LuaEntity Globals { get; } = new();
	public LuaEntities Entities { get; }

	// how loud each player who speaks right now is, from 0 to 1
	public Dictionary<int, float> Voices { get; } = new();

	// true while lua puts bones where it wants them
	public bool IsPosing { get; set; }

	// what the game shows
	public IGameWorld World { get; set; }

	// the player's screen, mouse and keyboard
	public IGameScreen Screen { get; set; } = new BareScreen();
	public MaterialApi Materials { get; }
	public MaterialProxies MaterialProxies { get; }
	public SurfaceApi Surface { get; }
	public StageApi Stage { get; }
	public PanelTree Panels { get; }
	public ControlPanels Controls { get; }

	// texts by the name that stands for them, like the game's own #close
	public Dictionary<string, string> Phrases { get; } = new( StringComparer.OrdinalIgnoreCase );

	public AmmoTypes Ammo { get; }
	public Dictionary<string, StockWeapon> StockWeapons { get; private set; } = new();

	// what surfaces are made of
	public Surfaces Surfaces { get; private set; } = new();

	// the names of the sounds each of gmod's own weapons makes
	public Dictionary<string, Dictionary<WeaponAct, string>> WeaponSounds { get; private set; } = new();

	// the materials of decals by the names they go by
	public Dictionary<string, List<string>> Decals { get; private set; } = new();

	// how bodies move for gmod's activities, by their names
	public Dictionary<string, Gesture> Gestures { get; private set; } = new();

	// the names of activities by their numbers, as far as they were looked up
	public Dictionary<int, string> ActivityNames { get; } = new();

	// the animations all player models have
	public PlayerSequences Sequences { get; private set; } = new( "" );

	// the gamemodes this server runs on, starting with the one all others are built on
	public List<string> Gamemodes { get; } = new();

	// where the server is, and which country the player is in
	public string Address { get; init; } = "";
	public string Country { get; init; } = "";

	// what the player held during the last two commands
	public PlayerButtons Buttons { get; private set; }
	public PlayerButtons LastButtons { get; private set; }

	// the command that weapons are acting on right now, or null
	public UserCommand? Predicted { get; private set; }

	// true while a command is run again because the server has answered an earlier one
	public bool IsRepeating { get; private set; }

	// lets scripts take part in how the player moves
	public MoveHooks MoveHooks { get; }

	// the entity index of the weapon lua wants the player to switch to, or 0
	public int SelectedWeapon { get; set; }

	// where the game keeps lua's settings and database, which lua cannot reach as files
	public IDataFolder Settings { get; }

	// the console variables that are kept
	public SavedSettings Saved { get; init; }

	// the player at this computer, or NULL until they exist
	public LuaEntity LocalPlayer => Entities.Find( Client.Player );

	// the player whose hands are seen, which is someone else while watching through their eyes
	public LuaEntity Viewer => Client.Player?.GetInt( "m_iObserverMode" ) == THROUGH_EYES && EntityApi.GetHandle( this, LocalPlayer, "m_hObserverTarget" ) is { IsValid: true, Kind: "Player" } watched ? watched : LocalPlayer;

	// the server's time as lua sees it, and the seconds between the last two frames
	public double Time { get; set; }
	public double FrameTime { get; private set; }

	// seconds since lua started, and how many frames there have been
	public double RealTime { get; private set; }
	public int FrameNumber { get; private set; }

	// raised with lines lua prints, and with errors and what does not work here
	public event Action<string> OnPrint;
	public event Action<string> OnWarning;

	private string unfinished_line = "";
	private (double Time, PlayerButtons Buttons, PlayerButtons LastButtons) before_move;
	private LuaValue hook_list;

	public ClientLua( GameClient client, IDataFolder data, IDataFolder settings )
	{
		Client = client;
		Data = data;
		Settings = settings;
		Saved = new SavedSettings( settings );
		Scripts = new LuaScripts( client.Lua.Files );
		Runtime = new LuaRuntime { OnPrint = line => OnPrint?.Invoke( line ) };
		Api = new LuaApi( Runtime );
		Api.OnMissing += name => OnWarning?.Invoke( $"not supported yet: {name}" );
		ConVars = new ConVars( this );
		Timers = new LuaTimers( this );

		World = new BareWorld( client );
		Entities = new LuaEntities( this );
		Materials = new MaterialApi( this );
		MaterialProxies = new MaterialProxies( this );
		Surface = new SurfaceApi( this );
		Stage = new StageApi( this );
		MoveHooks = new MoveHooks( this );
		Render = new RenderApi( this );
		Fog = new FogApi( this );
		_ = new ScreenPassApi( this );
		painter = new WorldPainter( this );
		Panels = new PanelTree( this );
		Controls = new ControlPanels( this );
		Ammo = new AmmoTypes( this );
		VectorApi.Add( Api );
		AngleApi.Add( Api );
		MatrixApi.Add( Api );
		UtilApi.Add( this );
		KeyValuesApi.Add( this );
		FileApi.Add( this );
		CreationApi.Add( this );
		GlobalApi.Add( this );
		EntityApi.Add( this );
		NetworkVarApi.Add( this );
		PlayerApi.Add( this );
		WeaponApi.Add( this );
		GameApi.Add( this );
		TraceApi.Add( this );
		RecordApi.Add( this );
		ScreenApi.Add( this );
		PanelApi.Add( this );
		UserMessageApi.Add( this );
		GameEventApi.Add( this );
		WebApi.Add( this );
		Net = new NetApi( this );
		Sql = new SqlApi( this );
		Sounds = new SoundApi( this );
		SequenceApi.Add( this );
		BoneApi.Add( this );
		EntityStateApi.Add( this );
		MapSurfaceApi.Add( this );
		PhysicsApi.Add( this );
		BulletApi.Add( this );
		DecalApi.Add( this );
		Effects = new EffectApi( this );
		Particles = new ParticleApi( this );
		ParticleSystems = new ParticleSystemApi( this );
		Lights = new LightApi( this );
		Beams = new BeamApi( this );
		Ropes = new RopeApi( this );
		Addons = new AddonApi( this );
		EngineEntities = new EngineEntities( this );
		Overlay = new OverlayApi( this );
		PlayerActionApi.Add( this );
		ModelApi.Add( this );
		ServiceApi.Add( this );
		Weapon = new WeaponRunner( this );

		client.Commands.OnCommand += TakeCommand;
		client.NetworkVars.OnChanged += TellChange;
	}

	// tells scripts that the server is left, keeping what they saved
	public void Stop()
	{
		RunHook( "ShutDown" );
		Sql.Save();
		Sounds.Stop();
		Entities.Stop();
		Panels.Stop();
		Addons.Close();
		Client.Commands.OnCommand -= TakeCommand;
		Client.NetworkVars.OnChanged -= TellChange;
	}

	// puts something of the game in place of a gamemode's own function, like "base:ScoreboardShow", or a library's, like "notification.Kill"
	public void Replace( string address, Action<LuaCall> action )
	{
		replacements[address] = action;
	}

	// takes in gmod's own constants, ammo, weapons and fonts, given what reads them by name
	public void AddData( Func<string, string> read )
	{
		Api.AddConstants( read( "constants.txt" ) );
		Api.AddMissing( read( "members.txt" ) );
		ConVars.AddStandard( read( "convars.txt" ) );
		Ammo.AddStock( read( "ammo.txt" ) );
		StockWeapons = WeaponApi.ReadStock( read( "weapons.txt" ) );
		WeaponSounds = WeaponApi.ReadSounds( read( "weapon_sounds.txt" ) );
		Surfaces = new Surfaces( read( "surfaces.txt" ) );
		Decals = DecalApi.ReadStock( read( "decals.txt" ) );
		Sounds.AddStock( read( "sounds.txt" ) );
		Gestures = Gesture.ReadAll( read( "gestures.txt" ) );
		Sequences = new PlayerSequences( read( "sequences.txt" ) );
		Surface.AddFonts( read( "fonts.txt" ) );
		Materials.AddStock( read( "images.txt" ) );
		AddPhrases( read( "phrases.txt" ), ' ' );

		foreach ( var file in Files.GetNames( PHRASE_FOLDER ).Where( file => file.EndsWith( ".properties" ) ).ToList() )
		{
			AddPhrases( LuaText.ToBytes( LuaText.Decode( Files.Read( $"{PHRASE_FOLDER}/{file}" ) ) ), '=' );
		}
	}

	// runs every script in gmod's order, for a gamemode that may be built on others
	public void Start( string gamemode )
	{
		Panels.FollowScreen();
		ConVars.AddGamemode( gamemode );
		Include( "includes/init.lua" );
		EntityApi.TakeOverLookups( this );
		Include( "derma/init.lua" );
		Include( "includes/modules/notification.lua" );
		ReplaceLibraries( address => !address.StartsWith( GLOBAL ) );
		LoadGamemode( BASE_GAMEMODE );

		foreach ( var folder in new[] { "autorun", "autorun/client", SCREEN_EFFECTS, "vgui", "matproxy" } )
		{
			foreach ( var file in Scripts.GetFiles( folder ).Where( file => file.EndsWith( ".lua" ) ) )
			{
				Include( $"{folder}/{file}" );
			}

			if ( folder == SCREEN_EFFECTS )
				ReplaceLibraries( address => address.StartsWith( GLOBAL ) );
		}

		Include( "skins/default.lua" );
		LoadGamemode( gamemode );
		Runtime.Globals["GAMEMODE"] = CallLibrary( "gamemode", "Get", gamemode );
		RunHook( "CreateTeams" );
		RunHook( "PreGamemodeLoaded" );

		foreach ( var kind in SCRIPTED )
		{
			LoadScripted( kind.Folder, kind.Global, kind.Library );
		}

		Ammo.AddCustom();
		RunHook( "OnGamemodeLoaded" );
		RunHook( "PostGamemodeLoaded" );
		RunHook( "Initialize" );
	}

	// moves lua's clocks on and runs what is due
	public void Think( double time, double frame_time )
	{
		Time = time;
		FrameTime = frame_time;
		RealTime += frame_time;
		FrameNumber++;

		for ( var i = waiting.Count; i > 0; i-- )
		{
			waiting.Dequeue()();
		}

		Entities.Update();
		Timers.Run();
		Sounds.Update();
		Effects.Think();
		Particles.Think();
		ParticleSystems.Think();
		RunHook( "Think" );
		RunHook( "Tick" );
		Panels.Think();
		(last_down, down) = (down, last_down);
		down.Clear();
		down.UnionWith( Enumerable.Range( 1, LAST_BUTTON ).Where( Screen.IsButtonDown ) );
		twice.Clear();

		foreach ( var button in down.Where( WasPressed ) )
		{
			if ( presses.TryGetValue( button, out var last ) && RealTime - last < DOUBLE_PRESS )
				twice.Add( button );

			presses[button] = twice.Contains( button ) ? double.MinValue : RealTime;
		}
	}

	// returns true if a key or mouse button just went down for the second time in quick succession
	public bool WasPressedTwice( int button )
	{
		return twice.Contains( button );
	}

	// returns true if a key or mouse button went down since the last frame
	public bool WasPressed( int button )
	{
		return down.Contains( button ) && !last_down.Contains( button );
	}

	public bool WasReleased( int button )
	{
		return !down.Contains( button ) && last_down.Contains( button );
	}

	// returns how scripts want the world to be seen, given how it would be, where the field of view is that of a 4:3 screen
	public Viewpoint GetView( in Viewpoint view, float near, float far )
	{
		var player = LocalPlayer;
		var width = Weapon.Call( "TranslateFOV", view.FieldOfView ) is { IsNumber: true } chosen ? (float)chosen.Number : view.FieldOfView;
		var answer = RunHook( "CalcView", player, VectorApi.Make( Api, view.Position ), AngleApi.Make( Api, view.Angles ), width, near, far ).Table;
		var is_shown = RunHook( "ShouldDrawLocalPlayer", player );
		var field = answer?["fov"] ?? default;

		return new Viewpoint(
			answer?["origin"].Reference is LuaVector position ? position.Value : view.Position,
			answer?["angles"].Reference is LuaVector angles ? angles.Value : view.Angles,
			field.IsNumber ? (float)field.Number : width,
			is_shown.IsNil ? answer is not null && answer["drawviewer"].IsTrue : is_shown.IsTrue );
	}

	// returns where scripts put the weapon in the player's view, given the eyes and where it would be
	public (Vector Position, Vector Angles) GetViewModelPlace( Vector eyes, Vector look, Vector position, Vector angles )
	{
		var view = SequenceApi.GetViewModel( this );
		var answer = RunHooks( "CalcViewModelView", EntityApi.GetHandle( this, Viewer, "m_hActiveWeapon" ), view, VectorApi.Make( Api, eyes ), AngleApi.Make( Api, look ), VectorApi.Make( Api, position ), AngleApi.Make( Api, angles ) );
		return (answer?[1].Reference is LuaVector place ? place.Value : position, answer?[2].Reference is LuaVector turn ? turn.Value : angles);
	}

	// returns how much of the usual the mouse turns the player, which is nothing while the weapon uses it
	public float GetSensitivity()
	{
		if ( Weapon.Call( "FreezeMovement" ).IsTrue )
			return 0;

		var field = World.Eyes.FieldOfView;
		return RunHook( "AdjustMouseSensitivity", 1, field, field ).TryNumber( out var share ) && share > 0 ? (float)share : 1;
	}

	// returns text from lua as it should be shown, with phrases like #close replaced
	public string ReadText( string text )
	{
		return LuaText.FromBytes( Surface.Translate( text ) );
	}

	// returns the direction from the player's eyes to what the mouse is over
	public Vector GetAim()
	{
		var (_, angles, field) = World.Eyes;
		field = Widen( field, (float)Screen.Width / Screen.Height );
		return Screen.IsCursorShown ? GetAim( angles, field, Screen.Cursor.X, Screen.Cursor.Y, Screen.Width, Screen.Height ) : SourceMath.GetAxes( angles ).Forward;
	}

	// returns the horizontal field of view of a screen that is as high as a 4:3 one with the given one
	public static float Widen( float field, float aspect )
	{
		return SourceMath.ToDegrees( 2 * MathF.Atan( MathF.Tan( SourceMath.ToRadians( field ) / 2 ) * aspect / SOURCE_ASPECT ) );
	}

	// returns the direction a point of a screen is in, for a horizontal field of view
	public static Vector GetAim( Vector angles, float field, float x, float y, float width, float height )
	{
		var (forward, left, up) = SourceMath.GetAxes( angles );
		var reach = MathF.Tan( SourceMath.ToRadians( field ) / 2 );
		var across = (x / width * 2 - 1) * reach;
		var down = (y / height * 2 - 1) * reach * height / width;
		return SourceMath.Normalize( forward - left * across - up * down );
	}

	// draws what scripts put in the world, and what they put on the screen meanwhile
	public void DrawWorld( IStage stage, ICanvas canvas )
	{
		Fog.Update();
		Surface.Draw( canvas, () =>
		{
			var (position, angles, field) = World.Eyes;
			Weapon.Call( "RenderScreen" );
			RunHook( "DrawMonitors" );
			RunHook( "RenderScene", VectorApi.Make( Api, position ), AngleApi.Make( Api, angles ), field );
		} );
		RunHook( "PreRender" );
		Surface.Draw( canvas, () =>
		{
			Stage.Draw( new SkyStage( stage, this ), painter.DrawSky );
			Stage.Draw( stage, () => painter.Draw( stage ) );
		} );
	}

	// draws what scripts put on the screen under the panels
	public void DrawHud( ICanvas canvas )
	{
		Surface.Draw( canvas, () =>
		{
			RunHook( "RenderScreenspaceEffects" );
			RunHook( "PreDrawHUD" );

			if ( ShowsHud )
				PaintHud();

			RunHook( "PostDrawHUD" );
		} );
	}

	private void PaintHud()
	{
		RunHook( "HUDPaintBackground" );
		Weapon.Call( "DrawHUDBackground" );
		RunHook( "HUDPaint" );
		Weapon.Call( "DrawHUD" );
		Weapon.DrawCrosshair();
		RunHook( "HUDDrawScoreBoard" );
		Panels.PaintHud();
	}

	// draws every open panel, and what scripts put over them
	public void DrawPanels( ICanvas canvas )
	{
		Surface.Draw( canvas, () =>
		{
			Weapon.DrawSelection();
			Panels.Paint();
			Overlay.DrawScreen();
			RunHook( "PostRenderVGUI" );
			RunHook( "DrawOverlay" );
			RunHook( "PostRender" );
		} );
	}

	// draws the settings that are open in the game's own menu
	public void DrawControls( ICanvas canvas )
	{
		Surface.Draw( canvas, Controls.Paint );
	}

	// does something on the next frame
	public void RunLater( Action action )
	{
		waiting.Enqueue( action );
	}

	// returns where an entity is and how it is turned
	public (Vector Position, Vector Angles) GetPlace( LuaEntity entity )
	{
		var (position, angles) = entity.Source is { } source ? World.GetPlace( source ) : (Vector.Zero, Vector.Zero);

		if ( entity.Parent is not { IsValid: true } parent || entity.Source is not null )
			return (entity.Position ?? position, entity.Angles ?? angles);

		// what is on something else keeps its place on it
		var (origin, turn) = GetParentPlace( entity, parent );
		return (origin + SourceMath.Rotate( entity.Position ?? position, turn ), SourceMath.Combine( turn, entity.Angles ?? angles ));
	}

	// returns where the part of its parent is that an entity is on
	public (Vector Position, Vector Angles) GetParentPlace( LuaEntity entity, LuaEntity parent )
	{
		var attachment = (int)EntityApi.GetNumber( entity, "m_iParentAttachment" );

		if ( ((int)EntityApi.GetNumber( entity, "m_fEffects" ) & FOLLOW_BONE) != 0 )
			return BoneApi.FindPlace( this, parent, attachment ) ?? GetPlace( parent );

		return GetAttachmentPlace( parent, attachment );
	}

	// returns where one of an entity's attachments is, or the entity itself if it has no such attachment
	public (Vector Position, Vector Angles) GetAttachmentPlace( LuaEntity entity, int attachment )
	{
		if ( attachment > 0 && FindModel( entity )?.Attachments.ElementAtOrDefault( attachment - 1 ) is { } name && World.GetAttachment( entity, name ) is { } place )
			return place;

		return GetPlace( entity );
	}

	// returns where an attachment of the entity a handle points at is, or null if there is no such entity
	public (Vector Position, Vector Angles)? GetEntityPlace( int handle, int attachment )
	{
		return Entities.FindHandle( handle ) is { IsValid: true } entity ? GetAttachmentPlace( entity, attachment ) : null;
	}

	// returns where an entity looks from and in which direction
	public (Vector Position, Vector Angles) GetEyes( LuaEntity entity )
	{
		var (position, angles) = GetPlace( entity );

		if ( entity.Source is not { } source || source.Class.FindSlot( "m_angEyeAngles[0]" ) < 0 )
			return (position, angles);

		var offset = new Vector( source.GetFloat( "m_vecViewOffset[0]" ), source.GetFloat( "m_vecViewOffset[1]" ), source.GetFloat( "m_vecViewOffset[2]" ) );

		if ( source == Client.Player )
			return (position + offset, new Vector( Client.Commands.Input.Pitch, Client.Commands.Input.Yaw, 0 ));

		// others' view height is not sent
		if ( offset == Vector.Zero )
			offset = source.GetVector( (source.GetInt( "m_fFlags" ) & DUCKING) != 0 ? "m_ViewOffsetDucked" : "m_ViewOffset" );

		return (position + offset, new Vector( source.GetFloat( "m_angEyeAngles[0]" ), source.GetFloat( "m_angEyeAngles[1]" ), 0 ));
	}

	public string GetModel( LuaEntity entity )
	{
		return entity.Model ?? (entity.Source is { } source ? Client.GetModelName( source ) : "");
	}

	// returns what is known of an entity's model, or null if nothing is
	public IModelInfo FindModel( LuaEntity entity )
	{
		return GetModel( entity ) is { Length: > 0 } model ? World.FindModel( model ) : null;
	}

	// runs a script by its path in the merged lua folder, reporting it if there is none
	public void Include( string path )
	{
		if ( Scripts.Find( path ) is { } file )
			TryRun( () => RunFile( file ) );
		else
			OnWarning?.Invoke( $"the server did not send {path}" );
	}

	// runs lua that is not in a file, under the name its errors should have
	public void RunText( string text, string name )
	{
		TryRun( () => Runtime.Call( Runtime.Load( System.Text.Encoding.Latin1.GetBytes( text ), name ) ) );
	}

	// runs a file the server sent, throwing its errors
	private void RunFile( string file )
	{
		Runtime.Call( Load( file ) );
	}

	// returns a file the server sent, ready to run
	public LuaClosure Load( string file )
	{
		used_scripts.Add( file );
		return Runtime.Load( Scripts.Read( file ), file );
	}

	// runs a script the server changed again, with all of the gamemode, weapon, entity or effect it is part of
	public void Reload( string file )
	{
		Scripts.Refresh();
		var path = LuaScripts.GetPath( file );
		var folders = path.Split( '/' );

		if ( folders.Length > 1 && SCRIPTED.FirstOrDefault( kind => kind.Folder == folders[0] ) is { Folder: not null } scripted )
		{
			foreach ( var (name, script) in FindScripted( scripted.Folder ).Where( found => found.Name == Path.GetFileNameWithoutExtension( folders[1] ) ) )
			{
				LoadScripted( scripted.Folder, scripted.Global, scripted.Library, name, script );
			}
		}
		else if ( !used_scripts.Contains( file ) )
		{
			return;
		}
		else if ( file.StartsWith( "gamemodes/" ) )
		{
			var active = Gamemodes[^1];
			Gamemodes.RemoveAll( name => name != BASE_GAMEMODE || name == folders[0] );
			LoadGamemode( BASE_GAMEMODE );
			LoadGamemode( active );
		}
		else
		{
			TryRun( () => RunFile( file ) );
		}
	}

	// loads a gamemode and registers it, unless that was done before
	public void LoadGamemode( string name )
	{
		if ( loading.Contains( name ) || Gamemodes.Contains( name ) )
			return;

		if ( Scripts.Find( $"{name}/gamemode/cl_init.lua" ) is not { } file )
		{
			OnWarning?.Invoke( $"the server did not send the gamemode {name}" );
			return;
		}

		var outer = Runtime.Globals["GM"];
		var gamemode = new LuaTable { ["Folder"] = $"gamemodes/{name}", ["FolderName"] = name, ["ThisClass"] = $"gamemode_{name}" };
		Runtime.Globals["GM"] = gamemode;
		loading.Push( name );
		TryRun( () => RunFile( file ) );
		loading.Pop();
		ReplaceFunctions( name, gamemode );

		Gamemodes.Add( name );
		var parent = gamemode["DerivedFrom"];
		CallLibrary( "gamemode", "Register", gamemode, name, parent.IsNil && name != BASE_GAMEMODE ? BASE_GAMEMODE : parent );
		Runtime.Globals["GM"] = outer;
	}

	// runs a hook through every addon and the gamemode, returning what it was answered with
	public LuaValue RunHook( string name, params ReadOnlySpan<LuaValue> arguments )
	{
		var all = new LuaValue[arguments.Length + 1];
		all[0] = name;
		arguments.CopyTo( all.AsSpan( 1 ) );
		return CallLibrary( "hook", "Run", all );
	}

	// runs a hook like the above, but returns everything it was answered with as a list, or null
	public LuaTable RunHooks( string name, params ReadOnlySpan<LuaValue> arguments )
	{
		if ( hook_list.IsNil )
			hook_list = Runtime.Call( Runtime.Load( "return function( ... ) return { hook.Run( ... ) } end"u8.ToArray(), "hooks" ) );

		return Call( hook_list, [name, .. arguments] ).Table;
	}

	// calls a function of a lua library, giving nil if either does not exist or it fails
	public LuaValue CallLibrary( string library, string name, params ReadOnlySpan<LuaValue> arguments )
	{
		return Runtime.Globals[library].Table?[name] is { IsNil: false } function ? Call( function, arguments ) : default;
	}

	// calls a function gmod's scripts keep for the engine, giving nil if there is none or it fails
	public LuaValue CallGlobal( string name, params ReadOnlySpan<LuaValue> arguments )
	{
		return Runtime.Globals[name] is { IsNil: false } function ? Call( function, arguments ) : default;
	}

	// calls a function and returns its first result, or reports its error and gives nil
	public LuaValue Call( in LuaValue function, params ReadOnlySpan<LuaValue> arguments )
	{
		return TryCall( function, out var result, arguments ) ? result : default;
	}

	// returns false after reporting the error if a function fails
	public bool TryCall( in LuaValue function, out LuaValue result, params ReadOnlySpan<LuaValue> arguments )
	{
		Exception problem;

		try
		{
			result = Runtime.Call( function, arguments );
			return true;
		}
		catch ( Exception error ) when ( error is LuaException or LuaTimeoutException )
		{
			problem = error;
		}

		result = default;
		Report( problem );
		return false;
	}

	// does something that runs lua, reporting its error
	public void TryRun( Action action )
	{
		Exception problem = null;

		try
		{
			action();
		}
		catch ( Exception error ) when ( error is LuaException or LuaTimeoutException or LuaSyntaxException )
		{
			problem = error;
		}

		if ( problem is not null )
			Report( problem );
	}

	// reports an error the way gmod's console shows them
	public void Report( Exception error )
	{
		// one that comes up in every frame would cost more to print than all else does
		if ( repeats.TryGetValue( error.Message, out var known ) && RealTime < known.Until )
		{
			repeats[error.Message] = known with { Count = known.Count + 1 };
			return;
		}

		if ( repeats.Count >= MAX_REPEATS )
			repeats.Clear();

		repeats[error.Message] = (0, RealTime + REPEAT_SECONDS);
		var traceback = (error as LuaException)?.Traceback ?? "";

		if ( known.Count > 0 )
			traceback += $"\n(and {known.Count} more like it)";

		OnWarning?.Invoke( $"[ERROR] {error.Message}{(traceback.Length > 0 ? "\n" : "")}{traceback}" );
	}

	// reports something that went wrong without being an error
	public void Warn( string text )
	{
		OnWarning?.Invoke( text );
	}

	// prints text that may be only part of a line
	public void Print( string text )
	{
		var lines = (unfinished_line + text).Split( '\n' );
		unfinished_line = lines[^1];

		foreach ( var line in lines[..^1] )
		{
			OnPrint?.Invoke( line );
		}
	}

	// takes in lines of a phrase and the text it stands for
	private void AddPhrases( string text, char separator )
	{
		foreach ( var line in text.Split( '\n' ) )
		{
			if ( line.IndexOf( separator ) is > 0 and var end && line[0] != '#' )
				Phrases[line[..end].Trim()] = line[(end + 1)..].TrimEnd( '\r' ).Replace( "\\n", "\n" );
		}
	}

	private void TellChange( int handle, string name, object old, object value )
	{
		if ( handle != NetworkVars.GLOBAL )
			NetworkVarApi.TellChange( this, Entities.FindHandle( handle ), name, old, value );
	}

	private void TakeCommand( UserCommand command )
	{
		LastButtons = Buttons;
		Buttons = command.Buttons;
		Predicted = command;
		TellButtons();
		Weapon.Run( command );
		Predicted = null;
	}

	// returns the server's time when it will run a command
	public double GetTime( UserCommand command )
	{
		var ahead = command.Number - Client.ProcessedCommand - 1;
		return (Client.Player.GetInt( "m_nTickBase" ) + ahead) * (double)Client.TickInterval;
	}

	// makes scripts see the time and buttons of a command until the move ends
	public void BeginMove( UserCommand command, PlayerButtons last, bool is_repeating )
	{
		before_move = (Time, Buttons, LastButtons);
		(Time, Buttons, LastButtons) = (GetTime( command ), command.Buttons, last);
		Predicted = command;
		IsRepeating = is_repeating;
	}

	// makes scripts see the present again
	public void EndMove()
	{
		(Time, Buttons, LastButtons) = before_move;
		Predicted = null;
		IsRepeating = false;
	}

	// runs the hooks for what the player pressed and let go of since the last command
	private void TellButtons()
	{
		for ( var button = 1; button != 0; button <<= 1 )
		{
			if ( ((int)(Buttons ^ LastButtons) & button) != 0 )
				RunHook( ((int)Buttons & button) != 0 ? "KeyPress" : "KeyRelease", LocalPlayer, button );
		}

		foreach ( var button in told.Except( down ).ToList() )
		{
			told.Remove( button );
			RunHook( "PlayerButtonUp", LocalPlayer, button );
		}

		// keys typed into a panel are not for the player
		if ( Panels.WantsKeyboard )
			return;

		foreach ( var button in down.Except( told ).ToList() )
		{
			told.Add( button );
			RunHook( "PlayerButtonDown", LocalPlayer, button );
		}
	}

	// returns the keys the player holds as commands tell them, which leaves out what is typed into a panel
	public ulong GetHeldKeys()
	{
		return Panels.WantsKeyboard ? 0 : down.Order().Take( UserCommand.MAX_KEYS ).Select( ( button, i ) => (ulong)button << i * 8 ).Aggregate( 0ul, ( all, key ) => all | key );
	}

	// replaces functions that gmod's own scripts made, before addons can change them
	private void ReplaceLibraries( Func<string, bool> filter )
	{
		foreach ( var (address, action) in replacements.Where( pair => pair.Key.Contains( '.' ) && filter( pair.Key ) ) )
		{
			Api.Add( address, call => Do( call, action ) );
		}
	}

	// replaces what a gamemode's own files gave it, before other gamemodes are built on it
	private void ReplaceFunctions( string name, LuaTable gamemode )
	{
		foreach ( var (address, action) in replacements.Where( pair => pair.Key.StartsWith( $"{name}:" ) ) )
		{
			var function = address[(name.Length + 1)..];
			gamemode[function] = Runtime.MakeFunction( function, call => Do( call, action ) );
		}
	}

	private static int Do( LuaCall call, Action<LuaCall> action )
	{
		action( call );
		return call.Return();
	}

	// loads each weapon, entity or effect
	private void LoadScripted( string folder, string global, string library )
	{
		foreach ( var (name, path) in FindScripted( folder ).ToList() )
		{
			LoadScripted( folder, global, library, name, path );
		}

		CallLibrary( library, "OnLoaded" );
	}

	// runs the script of one weapon, entity or effect and registers what it made
	private void LoadScripted( string folder, string global, string library, string name, string path )
	{
		var script = new LuaTable { ["Folder"] = $"{folder}/{name}" };

		if ( global == "SWEP" )
		{
			script["Base"] = "weapon_base";
			script["Primary"] = new LuaTable();
			script["Secondary"] = new LuaTable();
		}

		Runtime.Globals[global] = script;
		Include( path );
		CallLibrary( library, "Register", Runtime.Globals[global], name.ToLowerInvariant() );
		Runtime.Globals[global] = default;
	}

	// returns the names and scripts of the weapons, entities or effects in a folder, which are either one file or a folder of them
	private IEnumerable<(string Name, string Path)> FindScripted( string folder )
	{
		return Scripts.GetFiles( folder ).Where( file => file.EndsWith( ".lua" ) ).Select( file => (Name: file[..^".lua".Length], Path: $"{folder}/{file}") )
			.Concat( Scripts.GetFolders( folder ).Select( name => (Name: name, Path: FindMainScript( $"{folder}/{name}" )) ) )
			.Where( found => found.Path is not null ).OrderBy( found => found.Name.ToLowerInvariant(), StringComparer.Ordinal );
	}

	// returns the file of a scripted thing's folder that clients run, or null if it has none
	private string FindMainScript( string folder )
	{
		return new[] { $"{folder}/cl_init.lua", $"{folder}/shared.lua" }.FirstOrDefault( path => Scripts.Find( path ) is not null );
	}
}
