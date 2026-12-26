using System;
using Sandbox.UI;

// a screen filled with what gmod's lua draws
public sealed class LuaLayer : PanelComponent
{
	public PaintList List { get; set; }

	// who gets the mouse and keyboard, or null if this is only looked at
	public PanelTree Panels { get; set; }

	protected override void OnTreeFirstBuilt()
	{
		Panel.Style.PointerEvents = PointerEvents.None;
		Panel.AddChild( new LuaSurface { List = List, Panels = Panels } );
	}
}

// shows a list of what was drawn, and passes the mouse and keyboard to gmod's panels
public sealed class LuaSurface : Panel
{
	private const int FIRST_MOUSE = 107;

	public PaintList List { get; init; }
	public PanelTree Panels { get; init; }

	// how far from the top left the list's own top left is
	public Vector2 Offset { get; set; }

	// true if this is part of the game's own menu, which always gets the mouse
	public bool IsHosted { get; init; }

	// the web page that is typed into, or null
	private WebPage Page => Panels?.Focused?.Web?.Page as WebPage;

	public LuaSurface()
	{
		Style.Position = PositionMode.Absolute;
		Style.Width = Length.Percent( 100 );
		Style.Height = Length.Percent( 100 );
		Style.PointerEvents = PointerEvents.None;
		AcceptsFocus = true;
	}

	public override void Tick()
	{
		if ( IsHosted )
			Style.PointerEvents = PointerEvents.All;

		if ( Panels is null || IsHosted )
			return;

		// the game's own context menu points at the world wherever gmod's lets clicks through
		var is_world = SpawnMenuHost.IsContextOpen && Panels.Captured is null && Panels.Hovered is { IsWorldClicker: true };
		Style.PointerEvents = Panels.WantsMouse && !is_world ? PointerEvents.All : PointerEvents.None;
		var wants_keyboard = Panels.WantsKeyboard && !PlayScreen.IsPaused;

		if ( wants_keyboard && !HasFocus )
			Focus();
		else if ( !wants_keyboard && HasFocus )
			Blur();
	}

	public override void OnDraw( Painter painter )
	{
		painter.Translate( Offset );
		List.Paint( painter );
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		Panels?.PressMouse( GetButton( e.MouseButton ) );
		e.StopPropagation();
	}

	protected override void OnMouseUp( MousePanelEvent e )
	{
		Panels?.ReleaseMouse( GetButton( e.MouseButton ) );
		e.StopPropagation();
	}

	public override void OnMouseWheel( Vector2 value )
	{
		Panels?.TurnWheel( -MathF.Sign( value.y ) );
	}

	public override void OnButtonTyped( ButtonEvent e )
	{
		if ( PlayerScreen.FindButton( e.Button ) is > 0 and < FIRST_MOUSE and var key )
			Panels?.PressKey( key );

		e.StopPropagation = true;
	}

	public override void OnButtonEvent( ButtonEvent e )
	{
		if ( Page is { } page )
			page.PressKey( (uint)e.VirtualKey, e.KeyboardModifiers, e.Pressed );

		if ( !e.Pressed && PlayerScreen.FindButton( e.Button ) is > 0 and < FIRST_MOUSE and var key )
			Panels?.ReleaseKey( key );
	}

	public override void OnKeyTyped( char k )
	{
		Page?.Type( k );

		if ( !char.IsControl( k ) )
			Panels?.Type( k.ToString() );
	}

	// opens the game's menu over the scripts' panels, which get to know the key like any other
	protected override void OnEscape( PanelEvent e )
	{
		e.StopPropagation();
		Panels?.PressKey( PlayerScreen.ESCAPE );
		PlayScreen.PressEscape();
	}

	protected override void OnPaste( PasteEvent e )
	{
		Panels?.Type( e.ClipboardValue );
	}

	// returns gmod's number for a mouse button
	private static int GetButton( MouseButtons button )
	{
		return FIRST_MOUSE + button switch
		{
			MouseButtons.Right => 1,
			MouseButtons.Middle => 2,
			MouseButtons.Back => 3,
			MouseButtons.Forward => 4,
			_ => 0
		};
	}
}
