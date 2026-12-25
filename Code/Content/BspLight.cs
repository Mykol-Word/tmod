using Vector = System.Numerics.Vector3;

public enum BspLightKind
{
	Surface,
	Point,
	Spot,
	Sun,
	Flicker,
	Sky
}

// a light a map was lit by, as strong as it is on what it reaches, where 1 shows a white surface as white
public sealed record BspLight( BspLightKind Kind, Vector Origin, Vector Colour, Vector Direction, int Style )
{
	private const int SIZE = 88;

	// how far from its middle a spotlight starts to fade and where it ends, as cosines, and how sharply
	public float Inner { get; init; }
	public float Outer { get; init; }
	public float Exponent { get; init; }

	// nothing further is lit, unless it is 0
	public float Reach { get; init; }

	// how it fades with distance: not at all, evenly and by the square
	public Vector Fading { get; init; }

	public static List<BspLight> ReadAll( byte[] lump )
	{
		var view = new ByteView( lump );
		return Enumerable.Range( 0, view.Length / SIZE ).Select( i => Read( view, i * SIZE ) ).ToList();
	}

	// returns the light that arrives at a point from the light's direction, ignoring what is in between
	public Vector LightAt( Vector point, out Vector towards )
	{
		var path = Origin - point;
		var distance = path.Length();
		towards = distance > 0 ? path / distance : Vector.UnitZ;

		if ( Reach > 0 && distance > Reach )
			return Vector.Zero;

		var facing = -Vector.Dot( towards, Direction );

		if ( Kind == BspLightKind.Surface )
			return facing <= 0 ? Vector.Zero : Colour * facing / System.MathF.Max( 1, distance * distance );

		if ( Kind == BspLightKind.Spot )
			return facing <= Outer ? Vector.Zero : Colour * facing * Cone( facing ) / Fade( distance );

		return Kind == BspLightKind.Point ? Colour / Fade( distance ) : Vector.Zero;
	}

	private float Cone( float facing )
	{
		if ( facing >= Inner || Inner <= Outer )
			return 1;

		var share = (facing - Outer) / (Inner - Outer);
		return Exponent is 0 or 1 ? share : System.MathF.Pow( share, Exponent );
	}

	private float Fade( float distance )
	{
		var fade = Fading.X + Fading.Y * distance + Fading.Z * distance * distance;
		return System.MathF.Max( fade, 1 );
	}

	private static BspLight Read( ByteView view, int at )
	{
		return new BspLight( (BspLightKind)view.Int( at + 40 ), view.Vector( at ), view.Vector( at + 12 ), view.Vector( at + 24 ), view.Int( at + 44 ) )
		{
			Inner = view.Float( at + 48 ),
			Outer = view.Float( at + 52 ),
			Exponent = view.Float( at + 56 ),
			Reach = view.Float( at + 60 ),
			Fading = view.Vector( at + 64 )
		};
	}
}
