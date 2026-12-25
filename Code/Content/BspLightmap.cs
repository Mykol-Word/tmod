using System;
using Vector = System.Numerics.Vector3;

// the light a map was given when it was made, with the pieces of all its faces on one sheet
public sealed class BspLightmap
{
	public const int NO_STYLE = 255;

	private const int FACE_SIZE = 56;
	private const int SAMPLE_SIZE = 4;
	private const int STYLES = 4;
	private const int BUMPED_SETS = 4;
	private const int NARROWEST = 1024;
	private const int MOST_WIDTH = 256;
	private const int MOST_HEIGHT = 8192;

	// the place of a face on the sheet
	public readonly record struct Piece( int X, int Y, int Width, int Height );

	private readonly ByteView faces;
	private readonly Piece[] pieces;
	private readonly IReadOnlySet<int> dark_styles;

	public int Width { get; private set; } = NARROWEST;
	public int Height { get; private set; } = 1;

	// everything that lights the faces but the sun, if the map keeps the sun apart, and the sun
	public Vector[] Light { get; }
	public Vector[] Sun { get; }

	public bool HasLight { get; }
	public bool HasSunApart { get; }

	// lays out the light of faces, leaving out that of lights with the given styles
	public BspLightmap( byte[] faces, byte[] light, Func<int, bool> is_bumped, IReadOnlySet<int> dark_styles, int sun_style )
	{
		this.faces = new ByteView( faces );
		this.dark_styles = dark_styles;
		pieces = new Piece[faces.Length / FACE_SIZE];
		HasLight = Lay( light.Length );
		Light = new Vector[Width * Height];
		Sun = new Vector[Width * Height];
		HasSunApart = sun_style != 0;

		// the corner is for faces that were not lit, which show as they are
		Light[0] = Vector.One;

		for ( var face = 0; face < pieces.Length; face++ )
		{
			if ( pieces[face].Width > 0 )
				Fill( face, new ByteView( light ), is_bumped( face ) ? BUMPED_SETS : 1, sun_style );
		}
	}

	// returns where a face's light is, which has no size if it was not lit
	public Piece this[int face] => pieces[face];

	// returns true if lights of a style are off until something turns them on
	public bool IsDark( int style )
	{
		return dark_styles.Contains( style );
	}

	// finds a place for every face, the tallest first, and returns whether any is lit
	private bool Lay( int light_length )
	{
		var lit = new List<(int Face, int Width, int Height)>();

		for ( var face = 0; face < pieces.Length; face++ )
		{
			var width = faces.Int( face * FACE_SIZE + 36 ) + 1;
			var height = faces.Int( face * FACE_SIZE + 40 ) + 1;
			var start = faces.Int( face * FACE_SIZE + 20 );

			if ( start >= 0 && start < light_length && width is > 0 and <= MOST_WIDTH && height is > 0 and <= MOST_WIDTH )
				lit.Add( (face, width, height) );
		}

		var area = lit.Sum( piece => (long)piece.Width * piece.Height );

		while ( (long)Width * Width < area && Width < MOST_HEIGHT )
		{
			Width *= 2;
		}

		var (x, y, row) = (1, 0, 1);

		foreach ( var (face, width, height) in lit.OrderByDescending( piece => piece.Height ) )
		{
			if ( x + width > Width )
				(x, y, row) = (0, y + row, 0);

			// what is too much for a texture stays unlit
			if ( y + height > MOST_HEIGHT )
				break;

			pieces[face] = new Piece( x, y, width, height );
			x += width;
			row = Math.Max( row, height );
		}

		Height = y + row;
		return lit.Count > 0;
	}

	// adds up the lights of one face
	private void Fill( int face, ByteView light, int sets, int sun_style )
	{
		var piece = pieces[face];
		var start = faces.Int( face * FACE_SIZE + 20 );
		var size = piece.Width * piece.Height * SAMPLE_SIZE;

		for ( var i = 0; i < STYLES; i++ )
		{
			var style = faces.Byte( face * FACE_SIZE + 16 + i );

			if ( style == NO_STYLE )
				return;

			// the first set is for flat surfaces, the others for bumps facing three ways
			var from = start + i * size * sets;

			if ( from + size > light.Length )
				return;

			if ( IsDark( style ) )
				continue;

			var target = HasSunApart && style == sun_style ? Sun : Light;

			for ( var j = 0; j < piece.Width * piece.Height; j++ )
			{
				target[(piece.Y + j / piece.Width) * Width + piece.X + j % piece.Width] += ReadLight( light.Slice( from + j * SAMPLE_SIZE, SAMPLE_SIZE ) );
			}
		}
	}

	// returns a colour stored as bytes with a shared exponent
	private static Vector ReadLight( ReadOnlySpan<byte> sample )
	{
		return new Vector( sample[0], sample[1], sample[2] ) * MathF.Pow( 2, (sbyte)sample[3] ) / 255f;
	}
}
