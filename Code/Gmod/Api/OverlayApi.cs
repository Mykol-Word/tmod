using System;
using Vector = System.Numerics.Vector3;

// gmod's shapes and texts for finding mistakes, which show for a while and only to those with developer on
public sealed class OverlayApi
{
	private const string DEVELOPER = "developer";
	private const string FONT = "DebugFixed";
	private const int MAX_SHAPES = 2048;
	private const int LINE_HEIGHT = 12;
	private const int INFO_WIDTH = 400;
	private const float INFO_SECONDS = 5;
	private const float GRID_REACH = 512;
	private const float GRID_STEP = 64;

	private readonly ClientLua lua;
	private readonly List<(double End, Action Draw)> shapes = new();
	private readonly List<(double End, Action Draw)> texts = new();
	private readonly Dictionary<int, (string Text, double End)> notes = new();

	public OverlayApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		var white = new Paint( 255, 255, 255 );

		Paint Colour( LuaCall call, int index )
		{
			return call[index].Table is { } table ? SurfaceApi.ReadColour( table ) : white;
		}

		// adds something drawn in the world for the seconds that are one of its arguments
		void AddShape( string name, int seconds, Func<LuaCall, Action> read )
		{
			api.Add( $"debugoverlay.{name}", call =>
			{
				Keep( shapes, call.Number( seconds, 1 ), read( call ) );
				return call.Return();
			} );
		}

		void AddText( string name, int seconds, Func<LuaCall, Action> read )
		{
			api.Add( $"debugoverlay.{name}", call =>
			{
				Keep( texts, call.Number( seconds, 1 ), read( call ) );
				return call.Return();
			} );
		}

		AddShape( "Line", 3, call =>
		{
			var (from, to, colour, is_front) = (call.Vector( 1 ), call.Vector( 2 ), Colour( call, 4 ), call[5].IsTrue);
			return () => lua.Stage.DrawLine( from, to, colour, is_front );
		} );
		AddShape( "Triangle", 4, call =>
		{
			var (a, b, c, colour, is_front) = (call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), Colour( call, 5 ), call[6].IsTrue);
			return () =>
			{
				lua.Stage.DrawLine( a, b, colour, is_front );
				lua.Stage.DrawLine( b, c, colour, is_front );
				lua.Stage.DrawLine( c, a, colour, is_front );
			};
		} );
		AddShape( "Cross", 3, call =>
		{
			var (middle, size, colour, is_front) = (call.Vector( 1 ), (float)call.Number( 2 ), Colour( call, 4 ), call[5].IsTrue);
			return () => DrawCross( middle, Vector.Zero, size, [colour, colour, colour], is_front );
		} );
		AddShape( "Axis", 4, call =>
		{
			var (middle, angles, size, is_front) = (call.Vector( 1 ), call.Angle( 2 ), (float)call.Number( 3 ), call[5].IsTrue);
			return () => DrawCross( middle, angles, size, [new Paint( 255, 0, 0 ), new Paint( 0, 255, 0 ), new Paint( 0, 0, 255 )], is_front );
		} );
		AddShape( "Box", 4, call =>
		{
			var (origin, mins, maxs, colour) = (call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), Colour( call, 5 ));
			return () => lua.Stage.DrawEdges( origin, Vector.Zero, mins, maxs, colour, false );
		} );
		AddShape( "BoxAngles", 5, call =>
		{
			var (origin, mins, maxs, angles, colour) = (call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), call.Angle( 4 ), Colour( call, 6 ));
			return () => lua.Stage.DrawEdges( origin, angles, mins, maxs, colour, false );
		} );
		AddShape( "SweptBox", 6, call =>
		{
			var (from, to, mins, maxs) = (call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), call.Vector( 4 ));
			var (angles, colour) = (call.Angle( 5 ), Colour( call, 7 ));
			return () =>
			{
				lua.Stage.DrawEdges( from, angles, mins, maxs, colour, false );
				lua.Stage.DrawEdges( to, angles, mins, maxs, colour, false );
				lua.Stage.DrawLine( from, to, colour, false );
			};
		} );
		AddShape( "Sphere", 3, call =>
		{
			var (middle, size, colour, is_front) = (call.Vector( 1 ), (float)call.Number( 2 ), Colour( call, 4 ), call[5].IsTrue);
			return () => lua.Stage.DrawRings( middle, size, colour, is_front );
		} );
		AddShape( "Grid", 2, call =>
		{
			var middle = call.Vector( 1 );
			return () => DrawGrid( middle, white );
		} );
		AddText( "ScreenText", 4, call =>
		{
			var (x, y, text, colour) = ((float)call.Number( 1 ), (float)call.Number( 2 ), call.String( 3 ), Colour( call, 5 ));
			return () => lua.Surface.DrawText( text, FONT, x * lua.Screen.Width, y * lua.Screen.Height, colour );
		} );
		AddText( "Text", 3, call =>
		{
			var (place, text) = (call.Vector( 1 ), call.String( 2 ));
			return () => DrawText( place, 0, text, white );
		} );
		AddText( "EntityTextAtPosition", 4, call =>
		{
			var (place, line, text, colour) = (call.Vector( 1 ), call.Integer( 2 ), call.String( 3 ), Colour( call, 5 ));
			return () => DrawText( place, line, text, colour );
		} );
		api.Add( "Global.DebugInfo", call =>
		{
			notes[Math.Clamp( call.Integer( 1 ), 0, MAX_SHAPES )] = (call.String( 2 ), lua.RealTime + INFO_SECONDS);
			return call.Return();
		} );
	}

	// draws the shapes in the world
	public void DrawWorld()
	{
		Draw( shapes );
	}

	// draws the texts on the screen
	public void DrawScreen()
	{
		Draw( texts );

		foreach ( var (slot, (text, end)) in notes.ToList() )
		{
			if ( lua.RealTime > end )
				notes.Remove( slot );
			else
				lua.Surface.DrawText( text, FONT, lua.Screen.Width - INFO_WIDTH, (slot + 1) * LINE_HEIGHT, new Paint( 255, 255, 255 ) );
		}
	}

	private void Keep( List<(double, Action)> all, double seconds, Action draw )
	{
		if ( all.Count < MAX_SHAPES && lua.ConVars.Find( DEVELOPER ) is { Number: not 0 } )
			all.Add( (lua.RealTime + Math.Max( seconds, lua.FrameTime ), draw) );
	}

	private void Draw( List<(double End, Action Draw)> all )
	{
		foreach ( var (_, draw) in all )
		{
			draw();
		}

		all.RemoveAll( shape => lua.RealTime > shape.End );
	}

	private void DrawCross( Vector middle, Vector angles, float size, Paint[] colours, bool is_front )
	{
		var (forward, left, up) = SourceMath.GetAxes( angles );
		lua.Stage.DrawLine( middle - forward * size, middle + forward * size, colours[0], is_front );
		lua.Stage.DrawLine( middle - left * size, middle + left * size, colours[1], is_front );
		lua.Stage.DrawLine( middle - up * size, middle + up * size, colours[2], is_front );
	}

	private void DrawGrid( Vector middle, Paint colour )
	{
		for ( var offset = -GRID_REACH; offset <= GRID_REACH; offset += GRID_STEP )
		{
			lua.Stage.DrawLine( middle + new Vector( offset, -GRID_REACH, 0 ), middle + new Vector( offset, GRID_REACH, 0 ), colour, false );
			lua.Stage.DrawLine( middle + new Vector( -GRID_REACH, offset, 0 ), middle + new Vector( GRID_REACH, offset, 0 ), colour, false );
		}
	}

	private void DrawText( Vector place, int line, string text, Paint colour )
	{
		var (x, y, is_visible) = lua.Stage.ToScreen( place );

		if ( is_visible )
			lua.Surface.DrawText( text, FONT, x, y + line * LINE_HEIGHT, colour );
	}
}
