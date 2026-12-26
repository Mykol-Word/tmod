using System;
using System.Numerics;
using Sandbox.UI;

// draws the steps of a drawing
public static class PaintReplay
{
	private const float OUTLINE = 1;
	private const float SMALL = 0.0001f;

	// draws steps in their order
	public static void Replay( Painter painter, List<PaintStep> steps )
	{
		var transform = Matrix4x4.Identity;
		var clip = PaintStep.UNLIMITED;
		var i = 0;

		// clips only ever get smaller, so each change starts over from a scope without any
		while ( i < steps.Count )
		{
			// what is seen only in parts was already put where it belongs
			if ( steps[i].Shape == PaintShape.Group )
			{
				DrawGroup( painter, steps[i++] );
				continue;
			}

			using var scope = painter.Scope();

			if ( clip.Width >= 0 )
				painter.Clip( clip );

			if ( !transform.IsIdentity )
				painter.Transform = (Matrix)transform * painter.Transform;

			for ( ; i < steps.Count && steps[i].Shape is not (PaintShape.Clip or PaintShape.Transform or PaintShape.Group); i++ )
			{
				Draw( painter, steps[i] );
			}

			for ( ; i < steps.Count && steps[i].Shape is PaintShape.Clip or PaintShape.Transform; i++ )
			{
				if ( steps[i].Shape == PaintShape.Clip )
					clip = steps[i].Area;
				else
					transform = Flatten( steps[i].Transform );
			}
		}
	}

	// returns the part of a transform that matters on a flat screen, which moves everything to one point if it has no meaning
	private static Matrix4x4 Flatten( Matrix4x4 transform )
	{
		var flat = new Matrix3x2( transform.M11, transform.M12, transform.M21, transform.M22, transform.M41, transform.M42 );
		return float.IsFinite( flat.M11 + flat.M12 + flat.M21 + flat.M22 + flat.M31 + flat.M32 ) ? new Matrix4x4( flat ) : new Matrix4x4( default( Matrix3x2 ) );
	}

	private static void Draw( Painter painter, in PaintStep step )
	{
		painter.Stroke = Stroke.None;
		painter.BlendMode = step.Blend;

		switch ( step.Shape )
		{
			case PaintShape.Rect:
				painter.Fill = step.Colour;
				painter.Rect( step.Area );
				break;
			case PaintShape.Texture:
				DrawTexture( painter, step );
				break;
			case PaintShape.Polygon:
				painter.Fill = step.Texture is null ? step.Colour : Fill.Image( step.Texture, step.Colour, step.Area.Width, step.Area.Height, step.Area.Left, step.Area.Top, BackgroundRepeat.Repeat );
				painter.Polygon( step.Corners );
				break;
			case PaintShape.Line:
				painter.Stroke = Stroke.Solid( step.Colour, OUTLINE );
				painter.Line( new Vector2( step.Place.x + 0.5f, step.Place.y + 0.5f ), new Vector2( step.Place.z + 0.5f, step.Place.w + 0.5f ) );
				break;
			case PaintShape.Text:
				painter.TextStyle = PlayerScreen.GetStyle( step.Font, step.Colour );
				painter.BlendMode = step.Font.IsAdditive ? BlendMode.Lighten : step.Blend;
				painter.Text( step.Text, new Rect( step.Area.Position, 0 ) );
				break;
			case PaintShape.Clear:
				painter.Clear( step.Colour );
				break;
			case PaintShape.Filter:
				DrawFilter( painter, step.Area, step.Filter );
				break;
		}
	}

	private static void DrawGroup( Painter painter, in PaintStep step )
	{
		using var layer = painter.BeginLayer( step.Area, mask: new Painter.Mask( step.Texture, step.Area, MaskMode.Luminance ) );
		Replay( painter, step.Steps );
	}

	// blurs and recolours what is already drawn in an area
	private static void DrawFilter( Painter painter, Rect area, in CanvasFilter filter )
	{
		if ( area.Width <= 0 || area.Height <= 0 )
			return;

		var tint = filter.Tint;
		painter.BlendMode = BlendMode.Normal;
		painter.FilterBackdrop( area, new Painter.Filter { Blur = filter.Blur, Brightness = filter.Brightness, Saturation = filter.Saturation, Tint = new Color( tint.X, tint.Y, tint.Z ) } );

		var light = filter.Light;
		var darkness = -MathF.Min( MathF.Min( light.X, light.Y ), MathF.Min( light.Z, 0 ) );

		if ( darkness > 0 )
		{
			painter.Fill = Color.Black.WithAlpha( MathF.Min( darkness, 1 ) );
			painter.Rect( area );
		}

		if ( light.X <= 0 && light.Y <= 0 && light.Z <= 0 )
			return;

		painter.BlendMode = BlendMode.Lighten;
		painter.Fill = new Color( MathF.Max( light.X, 0 ), MathF.Max( light.Y, 0 ), MathF.Max( light.Z, 0 ) );
		painter.Rect( area );
	}

	// draws part of a texture, which may also be mirrored, repeated or turned
	private static void DrawTexture( Painter painter, in PaintStep step )
	{
		var (u0, v0, u1, v1) = (step.Place.x, step.Place.y, step.Place.z, step.Place.w);
		var area = step.Area;

		if ( step.Texture is null || area.Width <= 0 || area.Height <= 0 || MathF.Abs( u1 - u0 ) < SMALL || MathF.Abs( v1 - v0 ) < SMALL )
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
}
