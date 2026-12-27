using System;
using Sandbox.UI;

// the player's screen, mouse and keyboard as gmod's lua reaches them
public sealed class PlayerScreen : IGameScreen
{
	public const int ESCAPE = 70;
	private const int FIRST_KEYPAD = 37;
	private const int FIRST_MOUSE = 107;
	private const int NORMAL_WEIGHT = 400;

	// how much taller a line is than its letters, since windows gives fonts the height of a line
	private const float LINE = 1.172f;

	// names the engine has for keys that gmod calls something else, starting with the keypad
	private static readonly string[] KEYPAD = ["KP_0", "KP_1", "KP_2", "KP_3", "KP_4", "KP_5", "KP_6", "KP_7", "KP_8", "KP_9", "KP_DIVIDE"];

	// what gmod's console commands are called in the game's input settings
	private static readonly Dictionary<string, string> ACTIONS = new( StringComparer.OrdinalIgnoreCase )
	{
		["+attack"] = "Attack1",
		["+attack2"] = "Attack2",
		["+reload"] = "Reload",
		["+use"] = "Use",
		["+jump"] = "Jump",
		["+duck"] = "Duck",
		["+speed"] = "Run",
		["+walk"] = "Walk",
		["+forward"] = "Forward",
		["+back"] = "Backward",
		["+moveleft"] = "Left",
		["+moveright"] = "Right",
		["+menu"] = "Menu",
		["+menu_context"] = "ContextMenu",
		["+showscores"] = "Score",
		["+voicerecord"] = "Voice",
		["impulse 100"] = "Flashlight",
		["noclip"] = "Noclip",
		["undo"] = "Undo",
		["gmod_undo"] = "Undo",
		["messagemode"] = "Chat",
		["messagemode2"] = "TeamChat",
		["slot1"] = "Slot1",
		["slot2"] = "Slot2",
		["slot3"] = "Slot3",
		["slot4"] = "Slot4",
		["slot5"] = "Slot5",
		["slot6"] = "Slot6",
		["slot7"] = "Slot7",
		["slot8"] = "Slot8",
		["slot9"] = "Slot9",
		["slot0"] = "Slot0",
		["invprev"] = "SlotPrev",
		["invnext"] = "SlotNext",
		["+zoom"] = "Zoom",
		["gm_showhelp"] = "ShowHelp",
		["gm_showteam"] = "ShowTeam",
		["gm_showspare1"] = "ShowSpare1",
		["gm_showspare2"] = "ShowSpare2"
	};

	// what the mouse wheel does, which the engine has no name for
	private static readonly Dictionary<string, string> WHEEL = new( StringComparer.OrdinalIgnoreCase )
	{
		["invprev"] = "mwheelup",
		["invnext"] = "mwheeldown"
	};

	// gmod's names for keys the engine's interface calls something else
	private static readonly Dictionary<string, string> KEY_NAMES = new( StringComparer.OrdinalIgnoreCase )
	{
		["up"] = "UPARROW",
		["down"] = "DOWNARROW",
		["left"] = "LEFTARROW",
		["right"] = "RIGHTARROW",
		["pageup"] = "PGUP",
		["pagedown"] = "PGDN",
		["insert"] = "INS",
		["delete"] = "DEL"
	};

	private readonly LuaImages images;
	private readonly LuaView view;

	// what was on the screen when scripts last asked to read it
	private Bitmap pixels;

	public PlayerScreen( LuaImages images, LuaView view )
	{
		this.images = images;
		this.view = view;
	}

	// what moves and covers the screen, once there is a world
	public ScreenEffects Effects { get; set; }

	public int Width => (int)Screen.Width;
	public int Height => (int)Screen.Height;
	public bool HasFocus => Application.IsFocused;

	public (float X, float Y) Cursor
	{
		get => (Mouse.Position.x, Mouse.Position.y);
		set => Mouse.Position = new Vector2( value.X, value.Y );
	}

	public bool IsCursorShown { get; set; }

	// only what lua put there, since games cannot read what the player copied elsewhere
	public string Clipboard
	{
		get => copied;
		set
		{
			copied = value;
			Sandbox.UI.Clipboard.SetText( value );
		}
	}

	private string copied = "";

	public string Language => Sandbox.Language.SelectedCode;

	// raised with lines lua adds to the chat
	public event Action<IReadOnlyList<ChatPiece>> OnChat;

	// raised when lua has the player start typing, for their team or everyone, or stop
	public event Action<bool> OnOpenChat;
	public event Action OnCloseChat;

	public bool IsButtonDown( int button )
	{
		if ( button == ESCAPE )
			return PlayScreen.IsEscapeDown;

		if ( FunctionKeys.Find( button ) is { } number )
			return FunctionKeys.IsDown( number );

		return GetKey( button ) is { } key && Input.Keyboard.Down( key ) && !(FunctionKeys.IsHeld && FunctionKeys.Uses( key ));
	}

	// returns gmod's number for a key or mouse button the engine names, or 0
	public static int FindButton( string key )
	{
		var keypad = Array.FindIndex( KEYPAD, name => name.Equals( key, StringComparison.OrdinalIgnoreCase ) );
		return keypad >= 0 ? FIRST_KEYPAD + keypad : ScreenApi.FindButton( KEY_NAMES.GetValueOrDefault( key, key ) );
	}

	public string FindBinding( string command )
	{
		if ( WHEEL.TryGetValue( command, out var turn ) )
			return turn;

		return ACTIONS.TryGetValue( command, out var action ) ? Input.GetButtonOrigin( action, true )?.ToLowerInvariant() : null;
	}

	public string FindCommand( int button )
	{
		var name = ScreenApi.GetButton( button );
		return name is null ? null : ACTIONS.Keys.FirstOrDefault( command => name.Equals( FindBinding( command ), StringComparison.OrdinalIgnoreCase ) );
	}

	public void OpenChat( bool is_team )
	{
		OnOpenChat?.Invoke( is_team );
	}

	public void CloseChat()
	{
		OnCloseChat?.Invoke();
	}

	// returns the console command gmod would have on one of the game's inputs, or null
	public static string FindCommand( string action )
	{
		return ACTIONS.FirstOrDefault( pair => pair.Value == action ).Key;
	}

	public (float Width, float Height) Measure( string text, LuaFont font )
	{
		return (MeasureText( text, font ).x, font.Size);
	}

	// returns how large the engine draws text
	public static Vector2 MeasureText( string text, LuaFont font )
	{
		return new TextRendering.Scope( text, Color.White, GetSize( font ), GetFace( font.Face ), GetWeight( font ) ) { FontItalic = font.IsItalic }.Measure();
	}

	public (int Width, int Height)? FindImage( string path )
	{
		return images.FindSize( path );
	}

	public string[] FindLook( string material )
	{
		return LuaImages.FindLook( material );
	}

	public void Fade( in ScreenFade fade )
	{
		Effects?.Add( fade );
	}

	public void Shake( in ViewShake shake )
	{
		Effects?.Add( shake );
	}

	public Paint GetPixel( LuaTexture image, int x, int y )
	{
		var colour = image is not null ? images.GetPixel( image, x, y ) : pixels is not null && x < pixels.Width && y < pixels.Height ? pixels.GetPixel( x, y ).ToColor32() : default;
		return new Paint( colour.r, colour.g, colour.b, colour.a );
	}

	public void Refresh( LuaTexture image )
	{
		if ( image is null )
		{
			pixels?.Dispose();
			pixels = view.TakePicture().GetBitmap( 0 );
			return;
		}

		view.PaintNow();
		images.Forget( image );
	}

	public byte[] Capture( LuaTexture image, ScreenRect area, string kind, int quality )
	{
		var picture = image is null ? view.TakePicture() : images.Find( image );
		view.PaintNow();
		return LuaImages.Capture( picture, new Rect( area.X, area.Y, area.Width, area.Height ), kind, quality );
	}

	public void AddChat( IReadOnlyList<ChatPiece> pieces )
	{
		OnChat?.Invoke( pieces );
	}

	public void ShowCentered( string text )
	{
		Effects?.Add( HudText.InCenter( LuaText.FromBytes( text ) ) );
	}

	public void OpenUrl( string url )
	{
		Game.Overlay.OpenUrl( url );
	}

	public void AskToConnect( string address )
	{
		JoinOffer.Ask( address );
	}

	public IWebPage OpenPage()
	{
		return new WebPage( images.Lua );
	}

	public bool IsPauseMenuOpen => PlayScreen.IsPaused;

	public void OpenPauseMenu()
	{
		PlayScreen.IsPaused = true;
	}

	public void ClosePauseMenu()
	{
		PlayScreen.IsPaused = false;
	}

	// returns how the engine draws a font
	public static TextStyle GetStyle( LuaFont font, Color colour )
	{
		var style = new TextStyle( GetFace( font.Face ), GetSize( font ), colour )
		{
			FontWeight = GetWeight( font ),
			Italic = font.IsItalic,
			Alignment = TextFlag.LeftTop | TextFlag.DontClip | TextFlag.SingleLine
		};

		if ( font.HasOutline )
			style = style.WithOutline( Color.Black, 2 );

		if ( font.Blur > 0 )
			return style.WithShadow( colour, font.Blur, Vector2.Zero );

		return font.HasShadow ? style.WithShadow( Color.Black, 0, Vector2.One ) : style;
	}

	private static float GetSize( LuaFont font )
	{
		return MathF.Max( font.Size / LINE, 1 );
	}

	private static int GetWeight( LuaFont font )
	{
		return font.Weight == 0 ? NORMAL_WEIGHT : Math.Clamp( font.Weight, 100, 900 );
	}

	// returns the shipped font that looks most like one gmod has
	private static string GetFace( string face )
	{
		var name = face.ToLowerInvariant();

		if ( name.Contains( "courier" ) || name.Contains( "console" ) || name.Contains( "consolas" ) || name.Contains( "mono" ) )
			return "Roboto Mono";

		if ( name.Contains( "condensed" ) || name.Contains( "impact" ) || name.Contains( "coolvetica" ) )
			return "Roboto Condensed";

		return name.Contains( "poppins" ) || name.Contains( "montserrat" ) || name.Contains( "circular" ) ? "Poppins" : name.Contains( "inter" ) ? "Inter" : "Roboto";
	}

	private static string GetKey( int button )
	{
		if ( button >= FIRST_KEYPAD && button < FIRST_KEYPAD + KEYPAD.Length )
			return KEYPAD[button - FIRST_KEYPAD];

		return button >= FIRST_MOUSE ? $"mouse{button - FIRST_MOUSE + 1}" : ScreenApi.GetButton( button );
	}
}
