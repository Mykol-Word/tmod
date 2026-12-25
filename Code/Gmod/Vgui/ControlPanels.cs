// something scripts have a panel of settings for, under the tab and category they put it in
public sealed record ControlPanelEntry( string Tab, string Category, string Label, string Name, LuaTable Settings );

// shows the settings of tools and effects that scripts made, inside the game's own menu
public sealed class ControlPanels
{
	public const string TOOLS = "AAAAAAA_Main";
	public const string EFFECTS = "PostProcess";
	private const int DOCK_FILL = 1;
	private const int DOCK_TOP = 4;

	private readonly ClientLua lua;
	private LuaPanel frame;
	private LuaPanel list;
	private LuaPanel shown;

	// what the panel shown is for, or null if none was opened yet
	public string Shown { get; private set; }

	public ControlPanels( ClientLua lua )
	{
		this.lua = lua;
		lua.Replace( "spawnmenu.ActivateToolPanel", call =>
		{
			lua.CallLibrary( "spawnmenu", "SetActiveControlPanel", call[2] );

			if ( call[2].Reference is LuaPanel { IsRemoved: false } panel )
				Show( panel, call[3].String?.Text ?? panel.Table["Name"].String?.Text );
		} );
	}

	// returns everything scripts have settings for, in the order they gave
	public IEnumerable<ControlPanelEntry> GetAll()
	{
		foreach ( var tab in ReadList( lua.CallLibrary( "spawnmenu", "GetTools" ) ) )
		{
			foreach ( var category in ReadList( tab["Items"] ) )
			{
				foreach ( var item in ReadList( category ) )
				{
					yield return new ControlPanelEntry( ReadText( tab["Name"] ), ReadText( category["Text"] ), ReadText( item["Text"] ), ReadText( item["ItemName"] ), item );
				}
			}
		}

		var effects = lua.CallLibrary( "list", "Get", EFFECTS ).Table;
		var key = LuaValue.Nil;

		while ( effects is not null && effects.Next( ref key, out var effect ) )
		{
			if ( effect.Table is { } settings && !settings["cpanel"].IsNil )
				yield return new ControlPanelEntry( EFFECTS, ReadText( settings["category"] ), ReadText( key ), key.String.Text, settings );
		}
	}

	// shows the panel of an entry, which for a tool also takes it out
	public void Open( ControlPanelEntry entry )
	{
		if ( entry.Tab != EFFECTS )
		{
			lua.CallLibrary( "spawnmenu", "ActivateTool", entry.Name );
			return;
		}

		if ( lua.CallLibrary( "controlpanel", "Get", entry.Name ).Reference is not LuaPanel panel )
			return;

		if ( !panel.Table["m_bInitialized"].IsTrue )
			lua.Panels.CallMethod( panel, "FillViaTable", new LuaTable { ["Text"] = entry.Name, ["ControlPanelBuildFunction"] = entry.Settings["cpanel"] } );

		Show( panel, entry.Name );
	}

	// puts what is shown at a part of the screen, or hides it
	public void Place( ScreenRect? area )
	{
		if ( frame is null )
			return;

		if ( area is null && frame.IsVisible )
		{
			lua.CallGlobal( "CloseDermaMenus" );
			lua.Panels.Focus( null );
		}

		frame.IsVisible = area is not null;

		if ( area is not { } place )
			return;

		(frame.X, frame.Y) = (float.Round( place.X ), float.Round( place.Y ));
		lua.Panels.SetSize( frame, place.Width, place.Height );
	}

	// draws what is shown where it is on the screen
	public void Paint()
	{
		if ( frame is { IsVisible: true } )
			lua.Panels.PaintTree( frame, (frame.X, frame.Y), new ScreenRect( frame.X, frame.Y, frame.Width, frame.Height ), 1 );
	}

	private void Show( LuaPanel panel, string name )
	{
		if ( frame is null )
			MakeFrame();

		if ( shown is { IsRemoved: false } )
			shown.IsVisible = false;

		(shown, Shown) = (panel, name);
		lua.Panels.CallMethod( list, "AddItem", panel );
		lua.Panels.CallMethod( panel, "Dock", DOCK_TOP );
		panel.IsVisible = true;
		PanelTree.Invalidate( list );
	}

	private void MakeFrame()
	{
		frame = lua.Panels.Create( "Panel", null, "ControlPanels" );
		frame.IsPaintedManually = true;
		frame.IsVisible = false;
		list = (LuaPanel)lua.CallLibrary( "vgui", "Create", "DScrollPanel", frame ).Reference;
		lua.Panels.CallMethod( list, "Dock", DOCK_FILL );
	}

	private string ReadText( in LuaValue value )
	{
		return lua.ReadText( value.String?.Text ?? "" );
	}

	// returns the tables in a list
	private static IEnumerable<LuaTable> ReadList( LuaValue value )
	{
		for ( var i = 1; value.Table?[i].Table is { } item; i++ )
		{
			yield return item;
		}
	}
}
