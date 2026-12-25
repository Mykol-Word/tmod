using System.Numerics;

// the kinds of steps a drawing is made of
public enum PaintShape
{
	Clip,
	Transform,
	Rect,
	Texture,
	Polygon,
	Line,
	Text,
	Clear,
	Filter,
	Stencil,
	Mark,
	Group
}

// one thing lua drew, or changed about how it draws
public readonly record struct PaintStep( PaintShape Shape )
{
	public static readonly Rect UNLIMITED = new( 0, 0, -1, -1 );

	// the pixels this covers, which for a group is all of it
	public Rect Area { get; init; }

	// where in a texture an area is, where a line starts and ends, or how much of a polygon's texture there is
	public Vector4 Place { get; init; }
	public Color Colour { get; init; }
	public float Degrees { get; init; }
	public Texture Texture { get; init; }
	public BlendMode Blend { get; init; }
	public Vector2[] Corners { get; init; }
	public string Text { get; init; }
	public LuaFont Font { get; init; }
	public Matrix4x4 Transform { get; init; }
	public CanvasFilter Filter { get; init; }
	public Stencil? Stencil { get; init; }

	// the number a mark gives every pixel
	public int Number { get; init; }

	// what a group is made of, whose texture is white where it is seen
	public List<PaintStep> Steps { get; init; }

	// true if this covers pixels
	public bool IsDrawing => Shape is PaintShape.Rect or PaintShape.Texture or PaintShape.Polygon or PaintShape.Line or PaintShape.Text;

	public static PaintStep Clip( Rect area )
	{
		return new PaintStep( PaintShape.Clip ) { Area = area };
	}

	public static PaintStep Move( Matrix4x4 transform )
	{
		return new PaintStep( PaintShape.Transform ) { Transform = transform };
	}

	// returns the same shape in one plain colour, since what is seen through a texture does not matter to stencils
	public PaintStep Fill( Color colour )
	{
		return Shape switch
		{
			PaintShape.Texture or PaintShape.Text when Degrees == 0 => new PaintStep( PaintShape.Rect ) { Area = Area, Colour = colour },
			PaintShape.Texture => new PaintStep( PaintShape.Polygon ) { Corners = GetCorners(), Colour = colour },
			_ => this with { Colour = colour, Texture = null, Blend = BlendMode.Normal }
		};
	}

	// returns the pixels this covers once it is moved
	public Rect GetBounds( Matrix4x4 transform )
	{
		var points = GetCorners().Select( corner => (Vector2)System.Numerics.Vector2.Transform( corner, transform ) ).ToList();
		var low = points.Aggregate( Vector2.Min );
		return new Rect( low, points.Aggregate( Vector2.Max ) - low );
	}

	private Vector2[] GetCorners()
	{
		if ( Shape == PaintShape.Polygon )
			return Corners;

		if ( Shape == PaintShape.Line )
			return [new Vector2( Place.x, Place.y ), new Vector2( Place.z + 1, Place.w + 1 )];

		var middle = Area.Center;
		var degrees = -Degrees;
		return new[] { Area.TopLeft, Area.TopRight, Area.BottomRight, Area.BottomLeft }.Select( corner => corner.RotateAround( middle, degrees ) ).ToArray();
	}
}
