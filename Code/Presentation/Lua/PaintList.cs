using System;
using System.Numerics;

// remembers what lua draws in a frame until the engine asks for it
public sealed class PaintList : ICanvas
{
	private const float SMALL = 0.0001f;
	private const int MAX_SIZE = 4096;

	private readonly LuaImages images;
	private readonly Studios studios;
	private readonly WorldViews views;
	private readonly StencilMasks masks;

	// everywhere that something could be drawn
	private readonly Rect everything;

	private readonly List<(Texture Texture, List<PaintStep> Steps)> targets = new();
	private readonly Stack<(Texture Texture, List<PaintStep> Steps)> outer = new();
	private readonly List<ScreenPass> passes = new();
	private List<PaintStep> screen = new();
	private List<PaintStep> steps;

	// what is shown of the screen's steps, which is all of them unless there are stencils
	private List<PaintStep> shown = new();

	// the steps of the frame before, whose room is used again
	private List<PaintStep> spare = new();

	// the texture being drawn on, or null for the screen
	private Texture target;

	// how drawing goes right now
	private Rect clip = PaintStep.UNLIMITED;
	private Matrix4x4 transform = Matrix4x4.Identity;
	private Stencil? stencil;
	private CanvasBlend? blend;

	// how the picture of the world is to be changed first
	public IReadOnlyList<ScreenPass> Passes => passes;

	// makes an empty list, with what shows other worlds and this one from elsewhere on it, or null for nothing, for a screen or for as far from the middle as given
	public PaintList( LuaImages images, Studios studios = null, WorldViews views = null, float reach = 0 )
	{
		everything = reach > 0 ? new Rect( -reach, -reach, reach * 2, reach * 2 ) : new Rect( 0, 0, MAX_SIZE, MAX_SIZE );
		masks = new StencilMasks( everything );
		this.images = images;
		this.studios = studios;
		this.views = views;
		steps = screen;
	}

	// forgets the last frame
	public void Reset()
	{
		(screen, spare) = (spare, screen);
		screen.Clear();
		steps = screen;
		target = null;
		targets.Clear();
		passes.Clear();
		outer.Clear();
		masks.Reset();
		(clip, transform, stencil, blend) = (PaintStep.UNLIMITED, Matrix4x4.Identity, null, null);
	}

	// draws what goes into textures so far, which has to happen before they are shown
	public void PaintTargets()
	{
		foreach ( var (texture, list) in targets )
		{
			PaintOn( texture, list );
		}

		targets.Clear();

		if ( target is not null )
			StartTarget( target );
	}

	// draws what goes into textures and gets the rest ready for the screen, once nothing more is added
	public void Finish()
	{
		PaintTargets();
		shown = masks.Apply( screen );
	}

	// draws what went on the screen so far on a texture instead
	public void PaintScreenOn( Texture texture )
	{
		PaintOn( texture, screen );
	}

	// draws what goes on the screen
	public void Paint( Painter painter )
	{
		PaintReplay.Replay( painter, shown );
	}

	public void Delete()
	{
		masks.Delete();
	}

	public void SetClip( ScreenRect? area )
	{
		clip = area is { } rect ? ToRect( rect ) : PaintStep.UNLIMITED;
		steps.Add( PaintStep.Clip( clip ) );
	}

	public void SetTransform( Matrix4x4 transform )
	{
		this.transform = transform;
		steps.Add( PaintStep.Move( transform ) );
	}

	public void SetStencil( Stencil? stencil )
	{
		this.stencil = stencil;
		steps.Add( new PaintStep( PaintShape.Stencil ) { Stencil = stencil } );
	}

	public void ClearStencil( int value )
	{
		steps.Add( new PaintStep( PaintShape.Mark ) { Number = value } );
	}

	public void SetBlend( CanvasBlend? blend )
	{
		this.blend = blend;
	}

	public void DrawRect( ScreenRect area, Paint colour )
	{
		Add( new PaintStep( PaintShape.Rect ) { Area = ToRect( area ), Colour = ToColour( colour ), Blend = FindBlend( null ) } );
	}

	public void DrawTexture( LuaMaterial material, ScreenRect area, float u0, float v0, float u1, float v1, float degrees, Paint colour )
	{
		var texture = images.Find( material.Texture );
		Add( new PaintStep( PaintShape.Texture ) { Area = ToRect( area ), Place = new Vector4( u0, v0, u1, v1 ), Degrees = degrees, Texture = texture, Blend = FindBlend( material ), Colour = texture is null ? Color.Transparent : ToColour( colour ) } );
	}

	public void DrawPolygon( LuaMaterial material, PolygonCorner[] corners, Paint colour )
	{
		if ( corners.Length < 3 )
			return;

		var texture = material is null ? null : images.Find( material.Texture );
		Add( new PaintStep( PaintShape.Polygon )
		{
			Corners = Array.ConvertAll( corners, corner => new Vector2( corner.X, corner.Y ) ),
			Texture = texture,
			Area = texture is null ? default : FindImage( corners ),
			Blend = FindBlend( material ),
			Colour = material is not null && texture is null ? Color.Transparent : ToColour( colour )
		} );
	}

	public void DrawLine( float x0, float y0, float x1, float y1, Paint colour )
	{
		Add( new PaintStep( PaintShape.Line ) { Place = new Vector4( x0, y0, x1, y1 ), Colour = ToColour( colour ), Blend = FindBlend( null ) } );
	}

	public void DrawText( string text, LuaFont font, float x, float y, Paint colour )
	{
		var size = stencil is null ? default : PlayerScreen.MeasureText( text, font );
		Add( new PaintStep( PaintShape.Text ) { Text = text, Font = font, Area = new Rect( x, y, size.x, size.y ), Colour = ToColour( colour ), Blend = FindBlend( null ) } );
	}

	public void DrawFilter( ScreenRect area, CanvasFilter filter )
	{
		var place = ToRect( area );
		steps.Add( new PaintStep( PaintShape.Filter ) { Area = transform.IsIdentity ? Limit( place, clip, everything ) : place, Filter = filter } );
	}

	public void DrawPass( ScreenPass pass )
	{
		if ( target is null )
			passes.Add( pass );
	}

	public void BeginTarget( LuaTexture target )
	{
		outer.Push( (this.target, steps) );
		StartTarget( target.IsTarget ? images.Find( target ) : null );
	}

	public void EndTarget()
	{
		if ( !outer.TryPop( out var before ) )
			return;

		// what was drawn on a texture so far has to stay ahead of what others did with it
		if ( before.Texture is not null )
			StartTarget( before.Texture );
		else
			(target, steps) = before;

		steps.Add( new PaintStep( PaintShape.Stencil ) { Stencil = stencil } );
	}

	public void Clear( Paint colour )
	{
		steps.Add( new PaintStep( PaintShape.Clear ) { Colour = ToColour( colour ) } );
	}

	public IStage BeginStage( StageCamera camera )
	{
		if ( studios is null || camera.Area.Width < 1 || camera.Area.Height < 1 )
			return null;

		if ( studios.Take( camera ) is not { } studio )
		{
			images.Lua.Api.ReportMissing( "this many cameras in a frame" );
			return null;
		}

		AddPicture( camera, studio.Texture );
		return studio.Stage;
	}

	public void DrawView( StageCamera camera )
	{
		if ( views is not null && camera.Area.Width >= 1 && camera.Area.Height >= 1 && views.Take( camera ) is { } texture )
			AddPicture( camera, texture );
	}

	// returns the part two areas share, the second of which may be unlimited
	public static Rect Limit( Rect area, Rect limit, Rect everything )
	{
		if ( limit.Width < 0 )
			limit = everything;

		var low = Vector2.Max( area.TopLeft, limit.TopLeft );
		return new Rect( low, Vector2.Max( Vector2.Min( area.BottomRight, limit.BottomRight ) - low, Vector2.Zero ) );
	}

	private void AddPicture( in StageCamera camera, Texture texture )
	{
		Add( new PaintStep( PaintShape.Texture ) { Area = ToRect( camera.Area ), Place = new Vector4( 0, 0, 1, 1 ), Texture = texture, Colour = Color.White } );
	}

	// adds what cannot be seen only if it leaves something for stencils
	private void Add( in PaintStep step )
	{
		if ( step.Colour.a > 0 || stencil is not null || steps.Count > 0 && steps[^1].Shape == PaintShape.Stencil )
			steps.Add( step );
	}

	private void PaintOn( Texture texture, List<PaintStep> list )
	{
		var ready = masks.Apply( list );
		using var painter = Painter.Begin( texture );
		PaintReplay.Replay( painter, ready );
	}

	private void StartTarget( Texture texture )
	{
		target = texture;
		steps = [PaintStep.Clip( clip ), PaintStep.Move( transform ), new PaintStep( PaintShape.Stencil ) { Stencil = stencil }];

		if ( texture is not null )
			targets.Add( (texture, steps) );
	}

	private BlendMode FindBlend( LuaMaterial material )
	{
		return blend switch
		{
			CanvasBlend.Add => BlendMode.Lighten,
			CanvasBlend.Multiply => BlendMode.Multiply,
			CanvasBlend.Premultiplied => BlendMode.PremultipliedAlpha,
			CanvasBlend.Usual => BlendMode.Normal,
			_ => material is { IsAdditive: true } ? BlendMode.Lighten : BlendMode.Normal
		};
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
