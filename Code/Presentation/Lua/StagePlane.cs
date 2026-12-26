using Sandbox.UI;
using Vector = System.Numerics.Vector3;
using WorldPanel = Sandbox.UI.WorldPanel;

// a flat surface in the world that lua draws on as if it was the screen
public sealed class StagePlane
{
	// how far from the middle anything can be seen
	private const float REACH = 4096;

	// a panel that counts in the same units as what is drawn on it
	private sealed class Sheet : WorldPanel
	{
		public Sheet( SceneWorld world ) : base( world )
		{
			Scale = 1;
			PanelBounds = new Rect( -REACH, -REACH, REACH * 2, REACH * 2 );
			Style.PointerEvents = PointerEvents.None;
		}
	}

	private readonly Sheet panel;
	private readonly PaintList list;

	public StagePlane( Scene scene, LuaImages images )
	{
		list = new PaintList( images, reach: REACH );
		panel = new Sheet( scene.SceneWorld );
		panel.AddChild( new LuaSurface { List = list, Offset = REACH } );
	}

	// puts the plane somewhere and returns what is drawn on it, one unit of which is as large as the scale
	public ICanvas Begin( Vector position, Vector angles, float scale )
	{
		var (forward, left, up) = SourceMath.GetAxes( angles );
		panel.Transform = new Transform( position, Rotation.LookAt( up, left ), scale / WorldPanel.ScreenToWorldScale );
		list.Reset();
		return list;
	}

	// draws what goes into textures, or shows nothing if the plane is not used
	public void Finish( bool is_used )
	{
		if ( is_used )
			list.Finish();
		else
			list.Reset();
	}

	public void Delete()
	{
		panel.Delete( true );
		list.Delete();
	}
}
