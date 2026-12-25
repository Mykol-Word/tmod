using Sandbox.UI;

// a part of the game's menu that shows the settings scripts made
public sealed class ControlPanelView : Panel
{
	private readonly LuaSurface surface;

	private static LuaView Lua => ServerSession.Lua;

	public ControlPanelView()
	{
		Style.Width = Length.Percent( 100 );
		Style.FlexGrow = 1;
		surface = AddChild( new LuaSurface { List = Lua.Controls, Panels = Lua.Lua.Panels, IsHosted = true } );
	}

	public override void Tick()
	{
		if ( !Lua.IsValid() )
			return;

		var area = Box.Rect;
		surface.Offset = -area.Position;
		Lua.PlaceControls( IsVisible && SpawnMenuHost.IsOpen ? area : null );
	}

	public override void OnDeleted()
	{
		if ( Lua.IsValid() )
			Lua.PlaceControls( null );
	}
}
