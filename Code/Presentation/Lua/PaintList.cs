using System;
using System.Numerics;
using Sandbox.Rendering;
using Sandbox.UI;

// remembers what lua draws in a frame until the engine asks for it
public sealed class PaintList : ICanvas
{
	private const float DEGREES = 180 / MathF.PI;
	private const float OUTLINE = 1;
	private const float SMALL = 0.0001f;

	private enum Shape
	{
		Clip,
		Transform,
		Rect,
		Texture,
		Polygon,
		Line,
		Text,
		Clear
	}

	private readonly record struct Step( Shape Shape )
	{
		public Rect Area { get; init; }
		public Vector4 Place { get; init; }
		public Color Colour { get; init; }
		public float Degrees { get; init; }
		public Texture Texture { get; init; }
		public bool IsAdditive { get; init; }
		public Vector2[] Corners { get; init; }
		public string Text { get; init; }
		public LuaFont Font { get; init; }
		public Matrix4x4 Transform { get; init; }
	}

	private readonly LuaImages images;
	private readonly Studios studios;
	private readonly List<Step> screen = new();
	private readonly List<(Texture Texture, List<Step> Steps)> targets = new();
	private readonly Stack<List<Step>> outer = new();
	private List<Step> steps;

	// makes an empty list, with the scenes that worlds shown on it are made in, or null if there can be none
	public PaintList( LuaImages images, Studios studios )
	{
		this.studios = studios;
		this.images = images;
		steps = screen;
	}

	// forgets the last frame
	public void Reset()
	{
		screen.Clear();
		targets.Clear();
		outer.Clear();
		steps = screen;
	}

	// draws what goes into textures, which has to happen before they are shown
	public void PaintTargets()
	{
		foreach ( var (texture, list) in targets )
		{
			using var painter = Painter.Begin( texture );
			Replay( painter, list );
		}

		targets.Clear();
	}

	// draws what goes on the screen
	public void Paint( Painter painter )
	{
		Replay( painter, screen );
	}

	public void SetClip( ScreenRect? area )
	{
		steps.Add( new Step( Shape.Clip ) { Area = area is { } rect ? ToRect( rect ) : new Rect( 0, 0, -1, -1 ) } );
	}

	public void SetTransform( Matrix4x4 transform )
	{
		steps.Add( new Step( Shape.Transform ) { Transform = transform } );
	}

	public void DrawRect( ScreenRect area, Paint colour )
	{
		if ( colour.Alpha > 0 )
			steps.Add( new Step( Shape.Rect ) { Area = ToRect( area ), Colour = ToColour( colour ) } );
	}

	public void DrawTexture( LuaMaterial material, ScreenRect area, float u0, float v0, float u1, float v1, float degrees, Paint colour )
	{
		if ( colour.Alpha > 0 && images.Find( material.Texture ) is { } texture )
			steps.Add( new Step( Shape.Texture ) { Area = ToRect( area ), Place = new Vector4( u0, v0, u1, v1 ), Degrees = degrees, Texture = texture, IsAdditive = material.IsAdditive, Colour = ToColour( colour ) } );
	}

	public void DrawPolygon( LuaMaterial material, PolygonCorner[] corners, Paint colour )
	{
		if ( colour.Alpha == 0 )
			return;

		var texture = material is null ? null : images.Find( material.Texture );

		if ( material is not null && texture is null )
			return;

		steps.Add( new Step( Shape.Polygon )
		{
			Corners = Array.ConvertAll( corners, corner => new Vector2( corner.X, corner.Y ) ),
			Texture = texture,
			Area = texture is null ? default : FindImage( corners ),
			IsAdditive = material?.IsAdditive ?? false,
			Colour = ToColour( colour )
		} );
	}

	public void DrawLine( float x0, float y0, float x1, float y1, Paint colour )
	{
		if ( colour.Alpha > 0 )
			steps.Add( new Step( Shape.Line ) { Place = new Vector4( x0, y0, x1, y1 ), Colour = ToColour( colour ) } );
	}

	public void DrawText( string text, LuaFont font, float x, float y, Paint colour )
	{
		if ( colour.Alpha > 0 )
			steps.Add( new Step( Shape.Text ) { Text = text, Font = font, Place = new Vector4( x, y, 0, 0 ), Colour = ToColour( colour ) } );
	}

	public void BeginTarget( LuaTexture target )
	{
		outer.Push( steps );
		steps = new List<Step>();

		if ( target.IsTarget && images.Find( target ) is { } texture )
			targets.Add( (texture, steps) );
	}

	public void EndTarget()
	{
		steps = outer.TryPop( out var list ) ? list : screen;
	}

	public void Clear( Paint colour )
	{
		steps.Add( new Step( Shape.Clear ) { Colour = ToColour( colour ) } );
	}

	public IStage BeginStage( StageCamera camera )
	{
		if ( studios is null || camera.Area.Width < 1 || camera.Area.Height < 1 )
			return null;

		var (stage, texture) = studios.Take( camera );
		steps.Add( new Step( Shape.Texture ) { Area = ToRect( camera.Area ), Place = new Vector4( 0, 0, 1, 1 ), Texture = texture, Colour = Color.White } );
		return stage;
	}

	private static void Replay( Painter painter, List<Step> steps )
	{
		var transform = Matrix4x4.Identity;
		var clip = new Rect( 0, 0, -1, -1 );
		var i = 0;

		// clips only ever get smaller, so each change starts over from a scope without any
		while ( i < steps.Count )
		{
			using var scope = painter.Scope();

			if ( clip.Width >= 0 )
				painter.Clip( clip );

			if ( !transform.IsIdentity )
				painter.Transform = (Matrix)transform * painter.Transform;

			for ( ; i < steps.Count && steps[i].Shape is not (Shape.Clip or Shape.Transform); i++ )
			{
				Draw( painter, steps[i] );
			}

			for ( ; i < steps.Count && steps[i].Shape is Shape.Clip or Shape.Transform; i++ )
			{
				if ( steps[i].Shape == Shape.Clip )
					clip = steps[i].Area;
				else
					transform = steps[i].Transform;
			}
		}
	}

	private static void Draw( Painter painter, in Step step )
	{
		painter.Stroke = Stroke.None;
		painter.BlendMode = step.IsAdditive ? BlendMode.Lighten : BlendMode.Normal;

		switch ( step.Shape )
		{
			case Shape.Rect:
				painter.Fill = step.Colour;
				painter.Rect( step.Area );
				break;
			case Shape.Texture:
				DrawTexture( painter, step );
				break;
			case Shape.Polygon:
				painter.Fill = step.Texture is null ? step.Colour : Fill.Image( step.Texture, step.Colour, step.Area.Width, step.Area.Height, step.Area.Left, step.Area.Top, BackgroundRepeat.Repeat );
				painter.Polygon( step.Corners );
				break;
			case Shape.Line:
				painter.Stroke = Stroke.Solid( step.Colour, OUTLINE );
				painter.Line( new Vector2( step.Place.x + 0.5f, step.Place.y + 0.5f ), new Vector2( step.Place.z + 0.5f, step.Place.w + 0.5f ) );
				break;
			case Shape.Text:
				painter.TextStyle = PlayerScreen.GetStyle( step.Font, step.Colour );
				painter.BlendMode = step.Font.IsAdditive ? BlendMode.Lighten : BlendMode.Normal;
				painter.Text( step.Text, new Rect( step.Place.x, step.Place.y, 0, 0 ) );
				break;
			case Shape.Clear:
				painter.Clear( step.Colour );
				break;
		}
	}

	// draws part of a texture, which may also be mirrored, repeated or turned
	private static void DrawTexture( Painter painter, in Step step )
	{
		var (u0, v0, u1, v1) = (step.Place.x, step.Place.y, step.Place.z, step.Place.w);
		var area = step.Area;

		if ( area.Width <= 0 || area.Height <= 0 || MathF.Abs( u1 - u0 ) < SMALL || MathF.Abs( v1 - v0 ) < SMALL )
			return;

		using var scope = painter.Scope();
		painter.Translate( area.Center );
		painter.Rotate( -step.Degrees );
		painter.Scale( MathF.Sign( u1 - u0 ), MathF.Sign( v1 - v0 ) );

		var (left, top) = (MathF.Min( u0, u1 ), MathF.Min( v0, v1 ));
		var width = area.Width / MathF.Abs( u1 - u0 );
		var height = area.Height / MathF.Abs( v1 - v0 );
		var is_whole = left == 0 && top == 0 && width == area.Width && height == area.Height;
		var is_repeated = left < 0 || top < 0 || left + area.Width / width > 1 + SMALL || top + area.Height / height > 1 + SMALL;
		var target = new Rect( -area.Width / 2, -area.Height / 2, area.Width, area.Height );

		if ( is_whole )
		{
			painter.Texture( step.Texture, target, step.Colour );
			return;
		}

		painter.Fill = Fill.Image( step.Texture, step.Colour, width, height, -left * width, -top * height, is_repeated ? BackgroundRepeat.Repeat : BackgroundRepeat.Clamp );
		painter.Rect( target );
	}

	// returns where the whole texture would be around a polygon, whose texture is not turned
	private static Rect FindImage( PolygonCorner[] corners )
	{
		var (left, top) = (corners.Min( corner => corner.X ), corners.Min( corner => corner.Y ));
		var (first_u, last_u) = (corners.MinBy( corner => corner.U ), corners.MaxBy( corner => corner.U ));
		var (first_v, last_v) = (corners.MinBy( corner => corner.V ), corners.MaxBy( corner => corner.V ));
		var width = last_u.U - first_u.U < SMALL ? 1 : MathF.Max( MathF.Abs( last_u.X - first_u.X ) / (last_u.U - first_u.U), 1 );
		var height = last_v.V - first_v.V < SMALL ? 1 : MathF.Max( MathF.Abs( last_v.Y - first_v.Y ) / (last_v.V - first_v.V), 1 );
		return new Rect( first_u.X - first_u.U * width - left, first_v.Y - first_v.V * height - top, width, height );
	}

	private static Rect ToRect( ScreenRect area )
	{
		return new Rect( area.X, area.Y, MathF.Max( area.Width, 0 ), MathF.Max( area.Height, 0 ) );
	}

	private static Color ToColour( Paint paint )
	{
		return new Color32( paint.Red, paint.Green, paint.Blue, paint.Alpha );
	}
}
