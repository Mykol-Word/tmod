using System;

// gmod's libraries for the mouse, keyboard, chat and language
public static class ScreenApi
{
	private const int LAST_MOUSE = 113;
	private const int LEFT_SHIFT = 79;
	private const int LEFT_CONTROL = 83;
	private const int PUBLIC_CHAT = 1;
	private const int CHAT_WIDTH = 500;
	private const int CHAT_HEIGHT = 250;

	// names in the order of gmod's button codes, where every key comes before the mouse
	private static readonly string[] BUTTONS = ("NONE 0 1 2 3 4 5 6 7 8 9 a b c d e f g h i j k l m n o p q r s t u v w x y z " +
		"KP_INS KP_END KP_DOWNARROW KP_PGDN KP_LEFTARROW KP_5 KP_RIGHTARROW KP_HOME KP_UPARROW KP_PGUP KP_SLASH KP_MULTIPLY KP_MINUS KP_PLUS KP_ENTER KP_DEL " +
		"[ ] SEMICOLON ' ` , . / \\ - = ENTER SPACE BACKSPACE TAB CAPSLOCK NUMLOCK ESCAPE SCROLLLOCK INS DEL HOME END PGUP PGDN PAUSE SHIFT RSHIFT ALT RALT CTRL RCTRL LWIN RWIN APP " +
		"UPARROW LEFTARROW DOWNARROW RIGHTARROW F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 CAPSLOCKTOGGLE NUMLOCKTOGGLE SCROLLLOCKTOGGLE MOUSE1 MOUSE2 MOUSE3 MOUSE4 MOUSE5 MWHEELUP MWHEELDOWN").Split( ' ' );

	// returns the name of a key or mouse button, or null if there is none
	public static string GetButton( int button )
	{
		return BUTTONS.ElementAtOrDefault( button );
	}

	// returns the number of a key or mouse button by its name, or 0
	public static int FindButton( string name )
	{
		return Math.Max( Array.FindIndex( BUTTONS, button => button.Equals( name, StringComparison.OrdinalIgnoreCase ) ), 0 );
	}

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var trapped = false;

		foreach ( var name in new[] { "input.IsKeyDown", "input.IsButtonDown", "input.IsMouseDown" } )
		{
			api.Add( name, call => call.Return( lua.Screen.IsButtonDown( call.Integer( 1 ) ) ) );
		}

		api.Add( "util.ScreenShake", call =>
		{
			lua.Screen.Shake( new ViewShake( ShakeCommand.Start, (float)call.Number( 2 ), (float)call.Number( 3 ), (float)call.Number( 4 ) ) );
			return call.Return();
		} );
		api.Add( "Player:ScreenFade", call =>
		{
			var colour = call[3].Table is { } table ? SurfaceApi.ReadColour( table ) : new Paint( 255, 255, 255 );

			if ( call.Entity( 1 ) == lua.LocalPlayer )
				lua.Screen.Fade( new ScreenFade( (float)call.Number( 4 ), (float)call.Number( 5 ), (FadeFlags)call.Integer( 2 ), (uint)(colour.Red | colour.Green << 8 | colour.Blue << 16 | colour.Alpha << 24) ) );

			return call.Return();
		} );
		api.Add( "input.IsShiftDown", call => call.Return( lua.Screen.IsButtonDown( LEFT_SHIFT ) || lua.Screen.IsButtonDown( LEFT_SHIFT + 1 ) ) );
		api.Add( "input.IsControlDown", call => call.Return( lua.Screen.IsButtonDown( LEFT_CONTROL ) || lua.Screen.IsButtonDown( LEFT_CONTROL + 1 ) ) );
		api.Add( "input.GetKeyName", call => call.Return( GetButton( call.Integer( 1 ) ) ) );
		api.Add( "input.GetKeyCode", call => call.Return( FindButton( call.String( 1 ) ) ) );
		api.Add( "input.LookupKeyBinding", call => call.Return( lua.Screen.FindCommand( call.Integer( 1 ) ) ?? LuaValue.Nil ) );
		api.Add( "input.WasMouseDoublePressed", call => call.Return( lua.WasPressedTwice( call.Integer( 1 ) ) ) );
		api.Add( "input.LookupBinding", call => call.Return( lua.Screen.FindBinding( call.String( 1 ) ) ) );
		api.Add( "input.SelectWeapon", call =>
		{
			lua.SelectedWeapon = call.Entity( 1 ).Index;
			return call.Return();
		} );
		api.Add( "input.StartKeyTrapping", call =>
		{
			trapped = true;
			return call.Return();
		} );
		api.Add( "input.IsKeyTrapping", call => call.Return( trapped ) );
		api.Add( "input.CheckKeyTrapping", call =>
		{
			var pressed = trapped ? Enumerable.Range( 1, LAST_MOUSE ).FirstOrDefault( button => lua.WasPressed( button ) ) : 0;

			if ( pressed == 0 )
				return call.Return();

			trapped = false;
			return call.Return( pressed );
		} );

		foreach ( var name in new[] { "Key", "Mouse" } )
		{
			api.Add( $"input.Was{name}Pressed", call => call.Return( lua.WasPressed( call.Integer( 1 ) ) ) );
			api.Add( $"input.Was{name}Released", call => call.Return( lua.WasReleased( call.Integer( 1 ) ) ) );
		}

		api.Add( "input.WasKeyTyped", call => call.Return( lua.WasPressed( call.Integer( 1 ) ) ) );

		foreach ( var name in new[] { "input.GetCursorPos", "gui.MousePos" } )
		{
			api.Add( name, call => lua.Screen.IsCursorShown ? call.Return( Math.Floor( lua.Screen.Cursor.X ), Math.Floor( lua.Screen.Cursor.Y ) ) : call.Return( 0, 0 ) );
		}

		foreach ( var name in new[] { "input.SetCursorPos", "gui.SetMousePos" } )
		{
			api.Add( name, call =>
			{
				lua.Screen.Cursor = (call.Integer( 1 ), call.Integer( 2 ));
				return call.Return();
			} );
		}

		api.Add( "gui.ScreenToVector", call => call.Return( VectorApi.Make( api, ClientLua.GetAim( lua.World.Eyes.Angles, ClientLua.Widen( lua.World.Eyes.FieldOfView, (float)lua.Screen.Width / lua.Screen.Height ), (float)call.Number( 1 ), (float)call.Number( 2 ), lua.Screen.Width, lua.Screen.Height ) ) ) );

		// adds functions that act as if the player had done something
		void AddFake( string name, Action<LuaCall> act )
		{
			api.Add( $"gui.Internal{name}", call =>
			{
				act( call );
				return call.Return();
			} );
		}

		AddFake( "MousePressed", call => lua.Panels.PressMouse( call.Integer( 1 ) ) );
		AddFake( "MouseDoublePressed", call => lua.Panels.PressMouse( call.Integer( 1 ) ) );
		AddFake( "MouseReleased", call => lua.Panels.ReleaseMouse( call.Integer( 1 ) ) );
		AddFake( "MouseWheeled", call => lua.Panels.TurnWheel( call.Integer( 1 ) ) );
		AddFake( "KeyCodePressed", call => lua.Panels.PressKey( call.Integer( 1 ) ) );
		AddFake( "KeyCodeTyped", call => lua.Panels.PressKey( call.Integer( 1 ) ) );
		AddFake( "KeyCodeReleased", call => lua.Panels.ReleaseKey( call.Integer( 1 ) ) );
		AddFake( "KeyTyped", call => lua.Panels.Type( ((char)Math.Clamp( call.Integer( 1 ), 0, char.MaxValue )).ToString() ) );
		AddFake( "CursorMoved", _ => { } );
		api.Add( "gui.MouseX", call => call.Return( lua.Screen.IsCursorShown ? Math.Floor( lua.Screen.Cursor.X ) : 0 ) );
		api.Add( "gui.MouseY", call => call.Return( lua.Screen.IsCursorShown ? Math.Floor( lua.Screen.Cursor.Y ) : 0 ) );
		api.Add( "gui.IsGameUIVisible", call => call.Return( lua.Screen.IsPauseMenuOpen ) );
		api.Add( "gui.IsConsoleVisible", call => call.Return( LuaValue.False ) );
		api.Add( "gui.HideGameUI", call =>
		{
			lua.Screen.ClosePauseMenu();
			return call.Return();
		} );
		api.Add( "gui.ActivateGameUI", call =>
		{
			lua.Screen.OpenPauseMenu();
			return call.Return();
		} );
		api.Add( "gui.OpenURL", call =>
		{
			var url = call.String( 1 );

			if ( url.StartsWith( "https://" ) || url.StartsWith( "http://" ) )
				lua.Screen.OpenUrl( url );

			return call.Return();
		} );
		api.Add( "Global.SetClipboardText", call =>
		{
			lua.Screen.Clipboard = call.String( 1 );
			return call.Return();
		} );

		api.Add( "language.Add", call =>
		{
			lua.Phrases[call.String( 1 )] = call.String( 2, "" );
			return call.Return();
		} );
		api.Add( "language.GetPhrase", call =>
		{
			var name = call.String( 1 );
			return call.Return( lua.Phrases.TryGetValue( name.StartsWith( '#' ) ? name[1..] : name, out var phrase ) ? phrase : name );
		} );
		api.Add( "Global.Localize", call => call.Return( lua.Phrases.TryGetValue( call.String( 1 ).TrimStart( '#' ), out var phrase ) ? phrase : call.String( 2, call.String( 1 ) ) ) );

		api.Add( "chat.AddText", call =>
		{
			lua.Screen.AddChat( ReadChat( lua, call ) );
			return call.Return();
		} );
		api.Add( "chat.Open", call =>
		{
			lua.Screen.OpenChat( call.Integer( 1, 0 ) != PUBLIC_CHAT );
			return call.Return();
		} );
		api.Add( "chat.Close", call =>
		{
			lua.Screen.CloseChat();
			return call.Return();
		} );
		api.Add( "chat.GetChatBoxPos", call => call.Return( lua.Screen.Height / 32, lua.Screen.Height - CHAT_HEIGHT - lua.Screen.Height / 5 ) );
		api.Add( "chat.GetChatBoxSize", call => call.Return( CHAT_WIDTH, CHAT_HEIGHT ) );
	}

	// returns the pieces of a chat line, where a colour goes for everything after it
	private static List<ChatPiece> ReadChat( ClientLua lua, LuaCall call )
	{
		var pieces = new List<ChatPiece>();
		Paint? colour = null;

		for ( var i = 1; i <= call.Count; i++ )
		{
			if ( call[i].Table is { } table )
			{
				colour = SurfaceApi.ReadColour( table );
				continue;
			}

			if ( call[i].Reference is LuaEntity { IsValid: true, Kind: "Player" } player )
			{
				var team = lua.CallLibrary( "team", "GetColor", EntityApi.GetNumber( player, "m_iTeamNum" ) ).Table;
				pieces.Add( new ChatPiece( lua.Client.GetPlayer( player.Index )?.Name ?? "", team is null ? null : SurfaceApi.ReadColour( team ) ) );
				continue;
			}

			pieces.Add( new ChatPiece( System.Text.Encoding.UTF8.GetString( System.Text.Encoding.Latin1.GetBytes( call.Runtime.ToText( call[i] ) ) ), colour ) );
		}

		return pieces;
	}
}
