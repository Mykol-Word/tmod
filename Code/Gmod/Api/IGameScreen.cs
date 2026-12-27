using System;

// a piece of a line of chat, with its colour if it has its own
public readonly record struct ChatPiece( string Text, Paint? Colour );

// the player's screen, mouse and keyboard as lua reaches them
public interface IGameScreen
{
	int Width { get; }
	int Height { get; }
	bool HasFocus { get; }

	// where the mouse is, and whether it is free to move over panels
	(float X, float Y) Cursor { get; set; }
	bool IsCursorShown { get; set; }

	// what the player copied last
	string Clipboard { get; set; }

	// the language gmod's texts are shown in, like "en"
	string Language { get; }

	bool IsButtonDown( int button );

	// returns the key or button bound to a console command, or null
	string FindBinding( string command );

	// returns how large text without line breaks is
	(float Width, float Height) Measure( string text, LuaFont font );

	// returns the console command on a key or button, or null
	string FindCommand( int button );

	// returns the size of an image the game itself has under a gmod path, or null if it has none
	(int Width, int Height)? FindImage( string path );

	// returns the settings that say how a material of an installed gmod covers what is behind it, or null if there is none
	string[] FindLook( string material );

	// returns the colour of an image at a pixel, or of the screen for null
	Paint GetPixel( LuaTexture image, int x, int y );

	// takes in what was drawn on a texture, or the screen for null, since its pixels were read last
	void Refresh( LuaTexture image );

	// returns a part of a texture, or the screen for null, as a file of a kind like "png", or null if there is no such kind
	byte[] Capture( LuaTexture image, ScreenRect area, string kind, int quality );

	void AddChat( IReadOnlyList<ChatPiece> pieces );

	// shows a text in the middle for a moment
	void ShowCentered( string text );

	// starts or stops typing in the chat
	void OpenChat( bool is_team );
	void CloseChat();

	// asks the player to open a page outside of the game
	void OpenUrl( string url );

	// asks the player whether to leave for another server
	void AskToConnect( string address );

	// returns a web page for a panel, or null if there can be none
	IWebPage OpenPage();

	// the game's own menu, which covers everything while it is open
	bool IsPauseMenuOpen { get; }
	void OpenPauseMenu();
	void ClosePauseMenu();
	void Fade( in ScreenFade fade );
	void Shake( in ViewShake shake );
}

// a screen nothing is shown on, for running lua without a player
public sealed class BareScreen : IGameScreen
{
	private const float LETTER_WIDTH = 0.5f;

	public int Width => 1920;
	public int Height => 1080;
	public bool HasFocus => true;
	public (float X, float Y) Cursor { get; set; }
	public bool IsCursorShown { get; set; }
	public string Clipboard { get; set; } = "";
	public string Language => "en";
	public bool IsPauseMenuOpen { get; private set; }

	// raised with lines of chat
	public event Action<string> OnChat;

	public bool IsButtonDown( int button )
	{
		return false;
	}

	public string FindBinding( string command )
	{
		return null;
	}

	public (float Width, float Height) Measure( string text, LuaFont font )
	{
		return (MathF.Round( text.Length * font.Size * LETTER_WIDTH ), font.Size);
	}

	public (int Width, int Height)? FindImage( string path )
	{
		return null;
	}

	public string[] FindLook( string material )
	{
		return null;
	}

	public Paint GetPixel( LuaTexture image, int x, int y )
	{
		return new Paint( 255, 255, 255 );
	}

	public void Refresh( LuaTexture image )
	{
	}

	public byte[] Capture( LuaTexture image, ScreenRect area, string kind, int quality )
	{
		return null;
	}

	public void AddChat( IReadOnlyList<ChatPiece> pieces )
	{
		OnChat?.Invoke( string.Concat( pieces.Select( piece => piece.Text ) ) );
	}

	public void ShowCentered( string text )
	{
		OnChat?.Invoke( text );
	}

	public void OpenChat( bool is_team )
	{
	}

	public void CloseChat()
	{
	}

	public string FindCommand( int button )
	{
		return null;
	}

	public void OpenUrl( string url )
	{
	}

	public void AskToConnect( string address )
	{
	}

	public IWebPage OpenPage()
	{
		return null;
	}

	public void OpenPauseMenu()
	{
		IsPauseMenuOpen = true;
	}

	public void ClosePauseMenu()
	{
		IsPauseMenuOpen = false;
	}

	public void Fade( in ScreenFade fade )
	{
	}

	public void Shake( in ViewShake shake )
	{
	}
}
