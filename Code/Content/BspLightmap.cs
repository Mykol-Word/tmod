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
	private readonly int sun_style;
	private readonly List<LightPart> parts = new();
	private LightPart[] parts_by_row;

	public int Width { get; private set; } = NARROWEST;
	public int Height { get; private set; } = 1;

	// everything that always lights the faces but the sun, if the map keeps the sun apart, and the sun
	public Vector[] Light { get; }
	public Vector[] Sun { get; }

	public bool HasLight { get; }
	public bool HasSunApart => sun_style != 0;

	// the rows of the sheet that lamps which flicker or get switched shine on
	public IReadOnlyList<LightPart> Parts => parts;

	// lays out the light of faces
	public BspLightmap( byte[] faces, byte[] light, Func<int, bool> is_bumped, int sun_style )
	{
		this.faces = new ByteView( faces );
		this.sun_style = sun_style;
		pieces = new Piece[faces.Length / FACE_SIZE];
		HasLight = Lay( light.Length );
		Light = new Vector[Width * Height];
		Sun = new Vector[Width * Height];

		// the corner is for faces that were not lit, which show as they are
		Light[0] = Vector.One;

		for ( var face = 0; face < pieces.Length; face++ )
		{
			if ( pieces[face].Width > 0 )
				Fill( face, new ByteView( light ), is_bumped( face ) ? BUMPED_SETS : 1 );
		}

		foreach ( var part in parts )
		{
			part.RemoveWeak();
		}

		parts.RemoveAll( part => part.Layers.Count == 0 );
	}

	// returns where a face's light is, which has no size if it was not lit
	public Piece this[int face] => pieces[face];

	// returns the light a style adds to a place on the sheet at its normal brightness
	public Vector GetLight( int style, int place )
	{
		return parts_by_row[place / Width] is { } part && part.Layers.TryGetValue( style, out var layer ) ? layer[place - part.Place.Y * Width] : Vector.Zero;
	}

	// returns true if lamps of a style can change how bright they are
	public bool IsChanging( int style )
	{
		return style is not (0 or NO_STYLE) && style != sun_style;
	}

	// returns the same number for faces that the same changing lamps shine on, which is 0 without any
	private int GetGroup( int face )
	{
		var group = 0;

		for ( var i = 0; i < STYLES; i++ )
		{
			var style = faces.Byte( face * FACE_SIZE + 16 + i );
			group = group << 8 | (IsChanging( style ) && style < LightPattern.STYLES ? style : 0);
		}

		return group;
	}

	// finds a place for every face, those with the same changing lamps together and the tallest first, and returns whether any is lit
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

		var (x, y, row, group) = (1, 0, 1, 0);
		var starts = new List<int>();

		foreach ( var (face, width, height) in lit.OrderBy( piece => GetGroup( piece.Face ) ).ThenByDescending( piece => piece.Height ) )
		{
			var is_new = GetGroup( face ) != group;

			if ( is_new || x + width > Width )
				(x, y, row) = (0, y + row, 0);

			if ( is_new )
			{
				group = GetGroup( face );
				starts.Add( y );
			}

			// what is too much for a texture stays unlit
			if ( y + height > MOST_HEIGHT )
				break;

			pieces[face] = new Piece( x, y, width, height );
			x += width;
			row = Math.Max( row, height );
		}

		Height = y + row;
		parts_by_row = new LightPart[Height];

		for ( var i = 0; i < starts.Count; i++ )
		{
			var end = i + 1 < starts.Count ? starts[i + 1] : Height;

			if ( end == starts[i] )
				continue;

			var part = new LightPart( (0, starts[i], 0), (Width, end - starts[i], 1) );
			parts.Add( part );
			Array.Fill( parts_by_row, part, starts[i], end - starts[i] );
		}

		return lit.Count > 0;
	}

	// adds up the lights of one face
	private void Fill( int face, ByteView light, int sets )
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

			if ( IsChanging( style ) && style >= LightPattern.STYLES )
				continue;

			var part = IsChanging( style ) ? parts_by_row[piece.Y] : null;
			var target = part?.GetLayer( style ) ?? (HasSunApart && style == sun_style ? Sun : Light);
			var top = piece.Y - (part?.Place.Y ?? 0);

			for ( var j = 0; j < piece.Width * piece.Height; j++ )
			{
				target[(top + j / piece.Width) * Width + piece.X + j % piece.Width] += ReadLight( light.Slice( from + j * SAMPLE_SIZE, SAMPLE_SIZE ) );
			}
		}
	}

	// returns a colour stored as bytes with a shared exponent
	private static Vector ReadLight( ReadOnlySpan<byte> sample )
	{
		return new Vector( sample[0], sample[1], sample[2] ) * MathF.Pow( 2, (sbyte)sample[3] ) / 255f;
	}
}
