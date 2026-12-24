using System.Numerics;

// a colour as gmod counts them, from 0 to 255
public readonly record struct Paint( byte Red, byte Green, byte Blue, byte Alpha = 255 );

// a rectangle on the screen
public readonly record struct ScreenRect( float X, float Y, float Width, float Height )
{
	public float Right => X + Width;
	public float Bottom => Y + Height;

	// returns the part two rectangles share, which may be empty
	public ScreenRect Overlap( ScreenRect other )
	{
		var x = float.Max( X, other.X );
		var y = float.Max( Y, other.Y );
		return new ScreenRect( x, y, float.Max( float.Min( Right, other.Right ) - x, 0 ), float.Max( float.Min( Bottom, other.Bottom ) - y, 0 ) );
	}

	public bool Contains( float x, float y )
	{
		return x >= X && y >= Y && x < Right && y < Bottom;
	}
}

// a corner of a polygon, with where in the texture it is
public readonly record struct PolygonCorner( float X, float Y, float U, float V );

// what gmod's lua draws on, in pixels of the screen or of a texture
public interface ICanvas
{
	// limits drawing to a part of the screen, or not at all
	void SetClip( ScreenRect? area );

	// moves everything drawn from here on
	void SetTransform( Matrix4x4 transform );

	void DrawRect( ScreenRect area, Paint colour );
	void DrawTexture( LuaMaterial material, ScreenRect area, float u0, float v0, float u1, float v1, float degrees, Paint colour );

	// draws a filled shape, plain if there is no material
	void DrawPolygon( LuaMaterial material, PolygonCorner[] corners, Paint colour );
	void DrawLine( float x0, float y0, float x1, float y1, Paint colour );
	void DrawText( string text, LuaFont font, float x, float y, Paint colour );

	// draws into a texture until the matching end
	void BeginTarget( LuaTexture target );
	void EndTarget();
	void Clear( Paint colour );

	// returns an empty world that is seen on this canvas through a camera
	IStage BeginStage( StageCamera camera );
}
