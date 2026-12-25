using System;

// how text panels measure, draw and edit what they hold
public static class PanelText
{
	private const int KEY_A = 11;
	private const int KEY_C = 13;
	private const int KEY_V = 32;
	private const int KEY_X = 34;
	private const int KEY_Z = 36;
	private const int KEY_ENTER = 64;
	private const int KEY_BACKSPACE = 66;
	private const int KEY_DELETE = 73;
	private const int KEY_HOME = 74;
	private const int KEY_END = 75;
	private const int KEY_LEFT_SHIFT = 79;
	private const int KEY_LEFT_CONTROL = 83;
	private const int KEY_UP = 88;
	private const int KEY_LEFT = 89;
	private const int KEY_DOWN = 90;
	private const int KEY_RIGHT = 91;
	private const int ENTRY_INSET = 3;
	private const double BLINK_TIME = 0.5;

	// returns the size of a label's text, which depends on its width if it is wrapped
	public static (float Width, float Height) GetSize( ClientLua lua, LuaPanel panel )
	{
		if ( !panel.IsWrapped )
			return lua.Surface.Measure( panel.Text, panel.Font );

		var lines = Wrap( lua, panel );
		return (lines.Max( line => lua.Surface.Measure( line, panel.Font ).Width ), lines.Count * lua.Surface.Measure( "Wg", panel.Font ).Height);
	}

	// draws what the engine shows on a panel by itself
	public static void Paint( ClientLua lua, LuaPanel panel )
	{
		if ( panel.HasBackground && panel.Background.Alpha > 0 )
			lua.Surface.DrawRect( 0, 0, panel.Width, panel.Height, panel.Background );

		if ( panel.Image is { } image )
			lua.Surface.DrawImage( image, panel.Width, panel.Height );

		if ( panel.Web?.Page is { } page )
			lua.Surface.DrawImage( page.Picture, panel.Width, panel.Height );
		else if ( panel.IsText )
			PaintLabel( lua, panel );
		else if ( panel.Rich is not null )
			PaintRich( lua, panel );
	}

	// draws a text entry's text, selection and caret
	public static void PaintEntry( ClientLua lua, LuaPanel panel, Paint colour, Paint highlight, Paint caret )
	{
		var editor = panel.Editor;
		var surface = lua.Surface;
		var lines = editor.Lines;
		var height = surface.Measure( "Wg", panel.Font ).Height;
		var (caret_line, caret_column) = editor.FindCaret();
		var caret_x = MeasureLine( lua, panel, lines[caret_line][..caret_column] );
		var has_focus = lua.Panels.Focused == panel;
		var top = editor.IsMultiline ? ENTRY_INSET : (panel.Height - height) / 2;
		var place = 0;

		editor.Scroll = has_focus ? Math.Clamp( editor.Scroll, Math.Max( caret_x - panel.Width + ENTRY_INSET * 3, 0 ), caret_x ) : 0;
		var first = editor.IsMultiline ? Math.Max( caret_line - (int)((panel.Height - ENTRY_INSET * 2) / height) + 1, 0 ) : 0;

		for ( var i = 0; i < lines.Length; i++ )
		{
			var line = lines[i];
			var y = top + (i - first) * height;

			if ( has_focus && editor.End > place && editor.Start <= place + line.Length && editor.Start != editor.End )
			{
				var from = MeasureLine( lua, panel, line[..Math.Clamp( editor.Start - place, 0, line.Length )] );
				var to = MeasureLine( lua, panel, line[..Math.Clamp( editor.End - place, 0, line.Length )] );
				surface.DrawRect( ENTRY_INSET + from - editor.Scroll, y, to - from, height, highlight );
			}

			if ( i >= first )
				surface.DrawText( LuaText.ToBytes( line ), panel.Font, ENTRY_INSET - editor.Scroll, y, colour );

			place += line.Length + 1;
		}

		if ( has_focus && lua.RealTime % (BLINK_TIME * 2) < BLINK_TIME )
			surface.DrawRect( ENTRY_INSET + caret_x - editor.Scroll, top + (caret_line - first) * height, 1, height, caret );
	}

	// puts the caret where the mouse is
	public static void PlaceCaret( ClientLua lua, LuaPanel panel, float x, float y )
	{
		var editor = panel.Editor;
		var lines = editor.Lines;
		var row = editor.IsMultiline ? Math.Clamp( (int)((y - ENTRY_INSET) / lua.Surface.Measure( "Wg", panel.Font ).Height), 0, lines.Length - 1 ) : 0;
		var wanted = x - ENTRY_INSET + editor.Scroll;
		var column = Enumerable.Range( 0, lines[row].Length + 1 ).MinBy( count => Math.Abs( MeasureLine( lua, panel, lines[row][..count] ) - wanted ) );
		editor.Move( editor.FindPlace( row, column ), IsHeld( lua, KEY_LEFT_SHIFT ) );
	}

	// does what a key does to a text entry
	public static void PressKey( ClientLua lua, LuaPanel panel, int key )
	{
		var editor = panel.Editor;
		var is_selecting = IsHeld( lua, KEY_LEFT_SHIFT );
		var old = editor.Text;
		var (line, column) = editor.FindCaret();

		if ( IsHeld( lua, KEY_LEFT_CONTROL ) )
		{
			PressShortcut( lua, editor, key );
		}
		else
		{
			switch ( key )
			{
				case KEY_LEFT:
					editor.Move( editor.Caret - 1, is_selecting );
					break;

				case KEY_RIGHT:
					editor.Move( editor.Caret + 1, is_selecting );
					break;

				case KEY_UP when editor.IsMultiline:
					editor.Move( editor.FindPlace( line - 1, column ), is_selecting );
					break;

				case KEY_DOWN when editor.IsMultiline:
					editor.Move( editor.FindPlace( line + 1, column ), is_selecting );
					break;

				case KEY_HOME:
					editor.Move( editor.FindPlace( line, 0 ), is_selecting );
					break;

				case KEY_END:
					editor.Move( editor.FindPlace( line, int.MaxValue ), is_selecting );
					break;

				case KEY_BACKSPACE:
					editor.Delete( false );
					break;

				case KEY_DELETE:
					editor.Delete( true );
					break;

				case KEY_ENTER when editor.IsMultiline:
					editor.Insert( "\n" );
					break;
			}
		}

		if ( editor.Text != old )
			lua.Panels.CallHook( panel, "OnTextChanged" );
	}

	private static void PressShortcut( ClientLua lua, TextEditor editor, int key )
	{
		switch ( key )
		{
			case KEY_A:
				editor.SelectAll();
				break;

			case KEY_C or KEY_X when editor.Selected.Length > 0:
				lua.Screen.Clipboard = editor.Selected;

				if ( key == KEY_X )
					editor.Insert( "" );

				break;

			case KEY_V:
				editor.Insert( lua.Screen.Clipboard );
				break;

			case KEY_Z:
				editor.Undo();
				break;
		}
	}

	// returns true if either of a pair of keys is down
	private static bool IsHeld( ClientLua lua, int left_key )
	{
		return lua.Screen.IsButtonDown( left_key ) || lua.Screen.IsButtonDown( left_key + 1 );
	}

	private static float MeasureLine( ClientLua lua, LuaPanel panel, string text )
	{
		return text.Length == 0 ? 0 : lua.Surface.Measure( LuaText.ToBytes( text ), panel.Font ).Width;
	}

	private static List<string> Wrap( ClientLua lua, LuaPanel panel )
	{
		var lines = new List<string> { "" };
		var limit = panel.Width - panel.InsetX;

		foreach ( var word in RichText.SplitWords( lua.Surface.Translate( panel.Text ) ) )
		{
			if ( word == "\n" )
				lines.Add( "" );
			else if ( lines[^1].Length > 0 && lua.Surface.Measure( lines[^1] + word.TrimEnd(), panel.Font ).Width > limit )
				lines.Add( word );
			else
				lines[^1] += word;
		}

		return lines;
	}

	private static void PaintLabel( ClientLua lua, LuaPanel panel )
	{
		if ( panel.Text.Length == 0 )
			return;

		var lines = panel.IsWrapped ? Wrap( lua, panel ) : lua.Surface.Translate( panel.Text ).Split( '\n' ).ToList();
		var height = lua.Surface.Measure( "Wg", panel.Font ).Height;

		// numbered like the keys of a number pad
		var column = (panel.Alignment - 1) % 3;
		var row = 2 - (panel.Alignment - 1) / 3;
		var y = row * (panel.Height - height * lines.Count) / 2;

		foreach ( var line in lines )
		{
			var x = column * (panel.Width - lua.Surface.Measure( line, panel.Font ).Width) / 2;
			var left = MathF.Floor( x + (column == 2 ? -panel.InsetX : panel.InsetX) );
			var top = MathF.Floor( y + panel.InsetY );

			if ( panel.Shadow.Distance > 0 )
				lua.Surface.DrawText( line, panel.Font, left + panel.Shadow.Distance, top + panel.Shadow.Distance, panel.Shadow.Colour );

			lua.Surface.DrawText( line, panel.Font, left, top, panel.Colour );
			y += height;
		}
	}

	private static void PaintRich( ClientLua lua, LuaPanel panel )
	{
		var height = GetLineHeight( lua, panel );
		var y = (float)ENTRY_INSET;

		foreach ( var line in GetShownLines( lua, panel ) )
		{
			var x = (float)ENTRY_INSET;

			foreach ( var piece in line )
			{
				lua.Surface.DrawText( piece.Text, panel.Font, x, y, piece.GetColour( lua.Time ) );
				x += lua.Surface.Measure( piece.Text, panel.Font ).Width;
			}

			y += height;
		}
	}

	// returns the name of the text that can be pressed at a point of a rich text panel, or null
	public static string FindLink( ClientLua lua, LuaPanel panel, float x, float y )
	{
		var row = (int)MathF.Floor( (y - ENTRY_INSET) / GetLineHeight( lua, panel ) );
		var left = (float)ENTRY_INSET;

		foreach ( var piece in GetShownLines( lua, panel ).ElementAtOrDefault( row ) ?? [] )
		{
			var width = lua.Surface.Measure( piece.Text, panel.Font ).Width;

			if ( x >= left && x < left + width )
				return piece.Link;

			left += width;
		}

		return null;
	}

	// returns how high all of a rich text panel's text is
	public static float GetFullHeight( ClientLua lua, LuaPanel panel )
	{
		return panel.Rich.Wrap( panel.Width - ENTRY_INSET * 2, panel.Font, lua.Surface ).Count * GetLineHeight( lua, panel ) + ENTRY_INSET * 2;
	}

	private static float GetLineHeight( ClientLua lua, LuaPanel panel )
	{
		return panel.Rich.LineHeight > 0 ? panel.Rich.LineHeight : lua.Surface.Measure( "Wg", panel.Font ).Height;
	}

	private static List<List<RichPiece>> GetShownLines( ClientLua lua, LuaPanel panel )
	{
		var lines = panel.Rich.Wrap( panel.Width - ENTRY_INSET * 2, panel.Font, lua.Surface );
		var shown = Math.Max( (int)((panel.Height - ENTRY_INSET * 2) / GetLineHeight( lua, panel )), 1 );
		return lines.Take( Math.Max( lines.Count - panel.Rich.Scroll, Math.Min( shown, lines.Count ) ) ).TakeLast( shown ).ToList();
	}
}
