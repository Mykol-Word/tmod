using System;

// every panel, and what makes them lay themselves out, react and draw
public sealed class PanelTree
{
	private const int LEFT_MOUSE = 107;
	private const int FULL = 255;
	private static readonly string[] WEB_CLASSES = ["HTML", "Awesomium", "Chromium"];

	private readonly ClientLua lua;
	private readonly List<LuaPanel> popups = new();
	private readonly List<LuaPanel> removed = new();
	private (int Width, int Height) screen;
	private (float X, float Y) cursor;

	// what panels without another parent are in
	public LuaPanel World { get; }
	public LuaPanel Hud { get; }

	public LuaPanel Hovered { get; private set; }
	public LuaPanel Focused { get; private set; }

	// the panel that gets the mouse wherever it is, or null
	public LuaPanel Captured { get; set; }

	// true while lua wants the mouse without having a panel for it
	public bool IsClickerOn { get; set; }

	// true if the mouse is needed to use what is open
	public bool WantsMouse => IsClickerOn || popups.Any( popup => popup.TakesMouse && IsShown( popup ) );

	// true if typing goes to a panel instead of moving the player, which only those in a popup can ask for
	public bool WantsKeyboard => FindKeyboardPopup() is not null;

	public List<LuaPanel> All => [.. GetTree( World ), .. GetTree( Hud )];

	public PanelTree( ClientLua lua )
	{
		this.lua = lua;
		World = new LuaPanel { ClassName = "Panel", Name = "GModBase", Meta = lua.Api.GetClass( "Panel" ) };
		Hud = new LuaPanel { ClassName = "Panel", Name = "HudGMod", Meta = lua.Api.GetClass( "Panel" ), TakesMouse = false };
	}

	// makes a panel of one of the engine's classes, or gives null if there is no such class
	public LuaPanel Create( string class_name, LuaPanel parent, string name )
	{
		if ( !PanelApi.CLASSES.Contains( class_name ) )
			return null;

		var panel = new LuaPanel
		{
			ClassName = class_name,
			Name = name,
			Meta = lua.Api.GetClass( "Panel" ),
			TakesKeyboard = class_name is "EditablePanel" or "TextEntry",
			Editor = class_name == "TextEntry" ? new TextEditor() : null,
			Rich = class_name == "RichText" || WEB_CLASSES.Contains( class_name ) ? new RichText() : null
		};

		if ( WEB_CLASSES.Contains( class_name ) )
			panel.Web = new WebView( lua, panel );

		SetParent( panel, parent ?? World );
		return panel;
	}

	public void SetParent( LuaPanel panel, LuaPanel parent )
	{
		if ( panel == parent || parent.IsInside( panel ) || panel.Parent == parent )
			return;

		if ( panel.Parent is { } old )
		{
			CallHook( old, "OnChildRemoved", panel );
			old.Children.Remove( panel );
			Invalidate( old );
		}

		panel.Parent = parent;
		parent.Children.Add( panel );
		CallHook( parent, "OnChildAdded", panel );

		if ( panel.Dock != PanelDock.None )
			Invalidate( parent );
	}

	// takes a panel away at the end of the frame
	public void Remove( LuaPanel panel )
	{
		if ( panel.IsRemoved || panel == World || panel == Hud )
			return;

		panel.IsRemoved = true;
		removed.Add( panel );

		if ( panel.Dock != PanelDock.None )
			Invalidate( panel.Parent );
	}

	// makes a panel independent of where its parent is and in front of everything else
	public void MakePopup( LuaPanel panel )
	{
		panel.IsPopup = true;
		panel.TakesMouse = true;
		panel.TakesKeyboard = true;
		MoveToFront( panel );
		Focus( null );
	}

	public void MoveToFront( LuaPanel panel )
	{
		if ( panel.IsPopup )
		{
			popups.Remove( panel );
			popups.Insert( panel.StaysAtBack ? 0 : popups.Count, panel );
			return;
		}

		panel.Parent.Children.Remove( panel );
		panel.Parent.Children.Add( panel );
	}

	public void MoveToBack( LuaPanel panel )
	{
		var siblings = panel.IsPopup ? popups : panel.Parent.Children;
		siblings.Remove( panel );
		siblings.Insert( 0, panel );
	}

	public void Focus( LuaPanel panel )
	{
		if ( Focused == panel )
			return;

		var old = Focused;
		Focused = panel;

		old?.Web?.Page?.Focus( false );
		panel?.Web?.Page?.Focus( true );

		if ( old is { IsRemoved: false } )
		{
			CallHook( old, "OnFocusChanged", LuaValue.False );
			CallHook( old, "OnLoseFocus" );
		}

		if ( panel is null )
			return;

		if ( panel.Editor is { SelectsOnFocus: true } editor )
			editor.SelectAll();

		CallHook( panel, "OnFocusChanged", LuaValue.True );
		CallHook( panel, "OnGetFocus" );
	}

	// returns true if a panel and everything it is in is visible
	public static bool IsShown( LuaPanel panel )
	{
		for ( ; panel is not null; panel = panel.Parent )
		{
			if ( !panel.IsVisible || panel.IsRemoved )
				return false;
		}

		return true;
	}

	public void SetSize( LuaPanel panel, float width, float height )
	{
		if ( !Resize( panel, width, height ) )
			return;

		if ( panel.Dock != PanelDock.None )
			Invalidate( panel.Parent );
	}

	public static void Invalidate( LuaPanel panel )
	{
		if ( panel is not null )
			panel.NeedsLayout = true;
	}

	// places the docked children of a panel and then lets its script place the others
	public void LayOut( LuaPanel panel )
	{
		if ( panel.IsLayingOut )
			return;

		panel.IsLayingOut = true;
		panel.NeedsLayout = false;
		ApplyScheme( panel );
		DockChildren( panel );
		CallHook( panel, "PerformLayout", panel.Width, panel.Height );
		panel.IsLayingOut = false;
	}

	// runs what panels do every frame
	public void Think()
	{
		FollowScreen();

		// what is hidden with the panel around it does not keep the keyboard
		if ( Focused is { } focused && !IsShown( focused ) )
			Focus( null );

		var all = GetShown();

		foreach ( var panel in all.Where( panel => !panel.IsRemoved ) )
		{
			CallHook( panel, "AnimationThink" );
			CallHook( panel, "Think" );
			panel.Web?.Update();
		}

		LayOutTree( World );
		LayOutTree( Hud );
		UpdateHover();
		RemoveMarked();
	}

	// draws the panels that are not in front of the game's own interface
	public void PaintHud()
	{
		PaintTree( Hud, (0, 0), new ScreenRect( 0, 0, screen.Width, screen.Height ), 1 );
	}

	public void Paint()
	{
		var area = new ScreenRect( 0, 0, screen.Width, screen.Height );
		PaintTree( World, (0, 0), area, 1 );

		var on_top = GetShown().Where( panel => panel.IsOnTop && !panel.IsPopup );

		foreach ( var panel in popups.OrderBy( popup => popup.IsOnTop ).Concat( on_top ).Where( IsShown ).ToList() )
		{
			if ( !panel.IsPaintedManually )
				PaintTree( panel, panel.GetOrigin(), area, GetOuterAlpha( panel ) );
		}
	}

	// draws one panel and what is in it, wherever the canvas is
	public void PaintTree( LuaPanel panel, (float X, float Y) origin, ScreenRect clip, float alpha )
	{
		if ( !panel.IsVisible || panel.IsRemoved )
			return;

		var surface = lua.Surface;
		var area = clip.Overlap( new ScreenRect( origin.X, origin.Y, panel.Width, panel.Height ) );
		alpha *= panel.Alpha / FULL;

		if ( area.Width <= 0 || area.Height <= 0 || alpha <= 0 )
			return;

		var own = panel.IsUnclipped ? clip : area;
		surface.Move( origin, own, alpha );

		if ( !CallHook( panel, "Paint", panel.Width, panel.Height ).IsTrue )
		{
			surface.Move( origin, own, alpha );
			PanelText.Paint( lua, panel );
		}

		foreach ( var child in panel.GetOrdered().ToList() )
		{
			if ( !child.IsPopup && !child.IsOnTop && !child.IsPaintedManually )
				PaintTree( child, (origin.X + child.X, origin.Y + child.Y), area, alpha );
		}

		if ( FindHook( panel, "PaintOver" ).IsNil )
			return;

		surface.Move( origin, own, alpha );
		CallHook( panel, "PaintOver", panel.Width, panel.Height );
	}

	// gives a mouse button to the panel under the mouse
	public void PressMouse( int button )
	{
		UpdateHover();

		if ( lua.RunHook( "VGUIMousePressAllowed", button ).IsTrue )
			return;

		var target = Captured ?? Hovered;

		if ( target is null || target == World )
		{
			Focus( null );
			lua.RunHook( "GUIMousePressed", button, VectorApi.Make( lua.Api, lua.GetAim() ) );
			lua.RunHook( "VGUIMousePressed", World, button );
			return;
		}

		if ( target.FindPopup() is { } popup )
			MoveToFront( popup );

		if ( target.Editor is not null && target.TakesKeyboard && target.IsEnabled || target.Web?.Page is not null )
			Focus( target );

		target.Web?.Page?.PressMouse( button - LEFT_MOUSE, true );

		if ( button == LEFT_MOUSE && target.Rich is not null && PanelText.FindLink( lua, target, cursor.X - target.GetOrigin().X, cursor.Y - target.GetOrigin().Y ) is { } link )
			CallMethod( target, "OnTextClicked", link );

		if ( !CallHook( target, "OnMousePressed", button ).IsTrue && button == LEFT_MOUSE && target.Editor is not null )
			PanelText.PlaceCaret( lua, target, cursor.X - target.GetOrigin().X, cursor.Y - target.GetOrigin().Y );

		lua.RunHook( "VGUIMousePressed", target, button );
	}

	public void ReleaseMouse( int button )
	{
		UpdateHover();

		if ( (Captured ?? Hovered) is { } target && target != World )
		{
			target.Web?.Page?.PressMouse( button - LEFT_MOUSE, false );
			CallHook( target, "OnMouseReleased", button );
		}
		else
			lua.RunHook( "GUIMouseReleased", button, VectorApi.Make( lua.Api, lua.GetAim() ) );
	}

	// gives a turn of the wheel to the panel under the mouse, or whatever around it takes it
	public void TurnWheel( int turn )
	{
		for ( var panel = Captured ?? Hovered; panel is not null; panel = panel.Parent )
		{
			if ( panel.Rich is { } rich )
				rich.ScrollTo( rich.Scroll + turn * 3 );

			panel.Web?.Page?.TurnWheel( turn );

			if ( !FindHook( panel, "OnMouseWheeled" ).IsNil && CallHook( panel, "OnMouseWheeled", turn ).IsTrue )
				return;
		}
	}

	// gives a key to the panel that is typed into
	public void PressKey( int key )
	{
		var target = Focused ?? FindKeyboardPopup();

		if ( target?.Editor is not null )
		{
			if ( !CallHook( target, "OnKeyCodeTyped", key ).IsTrue && Focused == target )
				PanelText.PressKey( lua, target, key );

			return;
		}

		PassKey( target, "OnKeyCodePressed", key );
	}

	public void ReleaseKey( int key )
	{
		PassKey( Focused ?? FindKeyboardPopup(), "OnKeyCodeReleased", key );
	}

	// types text into the panel that has the keyboard
	public void Type( string text )
	{
		if ( Focused is { Editor: { } editor } target && !CallHook( target, "AllowInput", LuaText.ToBytes( text ) ).IsTrue )
		{
			editor.Insert( text );
			CallHook( target, "OnTextChanged" );
		}
	}

	// calls what a script has for something that happens to a panel, if anything
	public LuaValue CallHook( LuaPanel panel, string name, params ReadOnlySpan<LuaValue> arguments )
	{
		return FindHook( panel, name ) is { IsNil: false } function ? lua.Call( function, [panel, .. arguments] ) : default;
	}

	// calls what a panel has under a name that the engine does not look for by itself
	public void CallMethod( LuaPanel panel, string name, params ReadOnlySpan<LuaValue> arguments )
	{
		var own = panel.Table[name];
		var function = own.IsNil ? lua.Api.Find( panel.Meta, name ) : own;

		if ( !function.IsNil )
			lua.Call( function, [panel, .. arguments] );
	}

	// lets go of what panels have open outside of lua
	public void Stop()
	{
		foreach ( var panel in All )
		{
			panel.Web?.Close();
		}
	}

	public LuaValue FindHook( LuaPanel panel, string name )
	{
		var own = panel.IsHookReady( name ) ? panel.Table[name] : default;
		return own.IsNil ? lua.Api.Find( panel.Meta, name ) : own;
	}

	// returns the front popup that takes the keyboard, or null
	private LuaPanel FindKeyboardPopup()
	{
		return popups.LastOrDefault( popup => popup.TakesKeyboard && IsShown( popup ) );
	}

	private void PassKey( LuaPanel panel, string hook, int key )
	{
		for ( ; panel is not null; panel = panel.Parent )
		{
			if ( FindHook( panel, hook ).IsNil )
				continue;

			CallHook( panel, hook, key );
			return;
		}
	}

	// returns a panel and everything in it
	private static List<LuaPanel> GetTree( LuaPanel panel )
	{
		var list = new List<LuaPanel>();
		AddTree( panel, list );
		return list;
	}

	// returns every panel that is not hidden, by itself or with one around it
	private List<LuaPanel> GetShown()
	{
		var list = new List<LuaPanel>();
		AddShown( World, list );
		AddShown( Hud, list );
		return list;
	}

	private static void AddShown( LuaPanel panel, List<LuaPanel> list )
	{
		if ( !panel.IsVisible || panel.IsRemoved )
			return;

		list.Add( panel );

		foreach ( var child in panel.Children )
		{
			AddShown( child, list );
		}
	}

	private static void AddTree( LuaPanel panel, List<LuaPanel> list )
	{
		list.Add( panel );

		foreach ( var child in panel.Children )
		{
			AddTree( child, list );
		}
	}

	// makes the outermost panels as large as the screen
	public void FollowScreen()
	{
		var size = (lua.Screen.Width, lua.Screen.Height);

		if ( screen == size )
			return;

		var old = screen;
		screen = size;
		Resize( World, screen.Width, screen.Height );
		Resize( Hud, screen.Width, screen.Height );

		if ( old.Width == 0 )
			return;

		foreach ( var panel in All.ToList() )
		{
			CallHook( panel, "OnScreenSizeChanged", old.Width, old.Height, screen.Width, screen.Height );
		}

		lua.RunHook( "OnScreenSizeChanged", old.Width, old.Height, screen.Width, screen.Height );
	}

	private void LayOutTree( LuaPanel panel )
	{
		if ( !panel.IsVisible || panel.IsRemoved )
			return;

		if ( panel.NeedsLayout )
			LayOut( panel );

		foreach ( var child in panel.Children.ToList() )
		{
			LayOutTree( child );
		}
	}

	private void ApplyScheme( LuaPanel panel )
	{
		if ( !panel.NeedsScheme )
			return;

		panel.NeedsScheme = false;
		CallHook( panel, "ApplySchemeSettings" );
	}

	// sizes and places docked children, each taking a side of what the ones before it left
	private void DockChildren( LuaPanel panel )
	{
		var free = new ScreenRect( panel.Padding.Left, panel.Padding.Top, panel.Width - panel.Padding.Left - panel.Padding.Right, panel.Height - panel.Padding.Top - panel.Padding.Bottom );
		var docked = panel.GetOrdered().Where( child => child.IsVisible && !child.IsRemoved && child.Dock != PanelDock.None ).ToList();

		foreach ( var child in docked.Where( child => child.Dock != PanelDock.Fill ) )
		{
			var margin = child.Margin;
			var (x, y) = (free.X + margin.Left, free.Y + margin.Top);
			var (width, height) = (free.Width - margin.Left - margin.Right, free.Height - margin.Top - margin.Bottom);

			switch ( child.Dock )
			{
				case PanelDock.Left:
					Place( child, x, y, child.Width, height );
					free = free with { X = x + child.Width + margin.Right, Width = free.Width - child.Width - margin.Left - margin.Right };
					break;

				case PanelDock.Right:
					Place( child, free.Right - margin.Right - child.Width, y, child.Width, height );
					free = free with { Width = free.Width - child.Width - margin.Left - margin.Right };
					break;

				case PanelDock.Top:
					Place( child, x, y, width, child.Height );
					free = free with { Y = y + child.Height + margin.Bottom, Height = free.Height - child.Height - margin.Top - margin.Bottom };
					break;

				case PanelDock.Bottom:
					Place( child, x, free.Bottom - margin.Bottom - child.Height, width, child.Height );
					free = free with { Height = free.Height - child.Height - margin.Top - margin.Bottom };
					break;
			}
		}

		foreach ( var child in docked.Where( child => child.Dock == PanelDock.Fill ) )
		{
			var margin = child.Margin;
			Place( child, free.X + margin.Left, free.Y + margin.Top, free.Width - margin.Left - margin.Right, free.Height - margin.Top - margin.Bottom );
		}
	}

	private void Place( LuaPanel panel, float x, float y, float width, float height )
	{
		panel.X = x;
		panel.Y = y;
		Resize( panel, width, height );
	}

	// returns false if the size was the same
	private bool Resize( LuaPanel panel, float width, float height )
	{
		width = Math.Max( MathF.Truncate( width ), panel.LowestWidth );
		height = Math.Max( MathF.Truncate( height ), panel.LowestHeight );

		if ( panel.Width == width && panel.Height == height )
			return false;

		panel.Width = width;
		panel.Height = height;
		panel.NeedsLayout = true;
		CallHook( panel, "OnSizeChanged", width, height );
		return true;
	}

	// finds what the mouse is over and tells the panels it moved from and to
	private void UpdateHover()
	{
		var last = cursor;
		cursor = lua.Screen.Cursor;
		var found = lua.Screen.IsCursorShown ? FindUnder( cursor.X, cursor.Y ) : null;

		if ( Captured is { IsRemoved: true } )
			Captured = null;

		if ( Hovered != found )
		{
			var old = Hovered;
			Hovered = found;

			if ( old is { IsRemoved: false } )
			{
				old.Table["Hovered"] = LuaValue.False;
				CallHook( old, "OnCursorExited" );
				lua.CallGlobal( "EndTooltip", old );
			}

			if ( found is not null )
			{
				found.Table["Hovered"] = LuaValue.True;
				CallHook( found, "OnCursorEntered" );
				lua.CallGlobal( "ChangeTooltip", found );
			}
		}

		if ( cursor != last && (Captured ?? Hovered) is { } target )
		{
			var (x, y) = target.GetOrigin();
			target.Web?.Page?.MoveMouse( cursor.X - x, cursor.Y - y );
			CallHook( target, "OnCursorMoved", cursor.X - x, cursor.Y - y );
		}
	}

	// returns the front panel at a point of the screen
	private LuaPanel FindUnder( float x, float y )
	{
		var open = popups.Where( IsShown ).OrderBy( popup => popup.IsOnTop ).Reverse().ToList();

		if ( open.Find( popup => popup.IsModal ) is { } modal )
			return FindInside( modal, modal.X, modal.Y, x, y );

		return open.Select( popup => FindInside( popup, popup.X, popup.Y, x, y ) ).FirstOrDefault( found => found is not null ) ?? FindInside( World, 0, 0, x, y );
	}

	private LuaPanel FindInside( LuaPanel panel, float left, float top, float x, float y )
	{
		if ( !panel.IsVisible || panel.IsRemoved || !panel.TakesMouse )
			return null;

		var hook = FindHook( panel, "TestHover" );
		var is_inside = hook.IsNil ? new ScreenRect( left, top, panel.Width, panel.Height ).Contains( x, y ) : lua.Call( hook, panel, x, y ).IsTrue;

		if ( !is_inside )
			return null;

		foreach ( var child in panel.GetOrdered().Reverse() )
		{
			if ( !child.IsPopup && FindInside( child, left + child.X, top + child.Y, x, y ) is { } found )
				return found;
		}

		return panel;
	}

	private static float GetOuterAlpha( LuaPanel panel )
	{
		var alpha = 1f;

		for ( panel = panel.Parent; panel is not null; panel = panel.Parent )
		{
			alpha *= panel.Alpha / FULL;
		}

		return alpha;
	}

	// takes away the panels marked for that, whose children go with them
	private void RemoveMarked()
	{
		foreach ( var panel in removed.ToList() )
		{
			foreach ( var gone in Enumerable.Reverse( GetTree( panel ) ) )
			{
				CallHook( gone, "OnRemove" );
				gone.IsRemoved = true;
				gone.Web?.Close();
				popups.Remove( gone );

				if ( Focused == gone )
					Focused = null;

				if ( Hovered == gone )
					Hovered = null;

				if ( Captured == gone )
					Captured = null;
			}

			if ( panel.Parent is { } parent )
			{
				CallHook( parent, "OnChildRemoved", panel );
				parent.Children.Remove( panel );
				Invalidate( parent );
			}
		}

		removed.RemoveAll( panel => panel.IsRemoved && panel.Parent?.Children.Contains( panel ) != true );
	}
}
