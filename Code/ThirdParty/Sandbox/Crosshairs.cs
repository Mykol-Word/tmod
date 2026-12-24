namespace Sandbox;

/// <summary>
/// The crosshairs sandbox mode's weapons draw, named for the weapon each is from.
/// </summary>
public static class Crosshairs
{
	/// <summary>
	/// Draws one weapon's crosshair around a point.
	/// </summary>
	public delegate void Draw( Painter painter, Vector2 center, Color color );

	public static void Pistol( Painter painter, Vector2 center, Color color )
	{
		using var scope = painter.Scope();

		painter.BlendMode = BlendMode.Normal;
		painter.Fill = color;
		painter.Stroke = Stroke.Solid( Color.Black, 1f ).WithAlignment( Stroke.StrokeAlignment.Outside );
		painter.Circle( center, 1.5f );
	}

	public static void Rifle( Painter painter, Vector2 center, Color color )
	{
		using var scope = painter.Scope();
		var gap = 16;
		var len = 12;
		var w = 2f;

		painter.BlendMode = BlendMode.Lighten;
		painter.Stroke = Stroke.Solid( color, w );
		painter.Line( center + Vector2.Left * (len + gap), center + Vector2.Left * gap );
		painter.Line( center - Vector2.Left * (len + gap), center - Vector2.Left * gap );
		painter.Line( center + Vector2.Up * (len + gap), center + Vector2.Up * gap );
		painter.Line( center - Vector2.Up * (len + gap), center - Vector2.Up * gap );
	}

	public static void Shotgun( Painter painter, Vector2 center, Color color )
	{
		using var scope = painter.Scope();
		var radius = 20;

		painter.BlendMode = BlendMode.Lighten;
		painter.Fill = Fill.None;
		painter.Stroke = Stroke.Solid( color, 2f );
		painter.Circle( center, radius );

		painter.Fill = color;
		painter.Stroke = Stroke.None;
		painter.Circle( center, 1.5f );
	}

	public static void Grenade( Painter painter, Vector2 center, Color color )
	{
		using var scope = painter.Scope();

		painter.BlendMode = BlendMode.Lighten;
		painter.Fill = color;
		painter.Stroke = Stroke.None;
		painter.Circle( center, 3f );
	}

	public static void Rpg( Painter painter, Vector2 center, Color color )
	{
		using var scope = painter.Scope();
		var w = 2;
		var squareSize = 64f;

		painter.BlendMode = BlendMode.Lighten;
		painter.Fill = Fill.None;
		painter.Stroke = Stroke.Solid( color, w );
		painter.Rect( new Rect( center - new Vector2( squareSize / 2 ), new Vector2( squareSize ) ) );
	}
}
