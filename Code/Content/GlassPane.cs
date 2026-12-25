using System;
using Vector = System.Numerics.Vector3;

// a window that broke into panels, with a letter for each saying whether it is still there, row by row from the corner up
public sealed record GlassPane( int Wide, int High, float PanelWidth, float PanelHeight, Vector Normal, Vector Corner, string Panels )
{
	private const char THERE = '1';
	private const int TEETH = 4;
	private const float SHORTEST = 0.06f;
	private const float LONGEST = 0.42f;
	private const float UNEVENNESS = 0.3f;

	// the most panels a window has each way
	public const int MOST = 16;

	// returns true if a panel is still there, or the frame around the window is where it would be
	public bool Has( int across, int up )
	{
		return across < 0 || up < 0 || across >= Wide || up >= High || Panels[across + up * Wide] == THERE;
	}

	// returns what is left of a window's unbroken surface, seen from both sides
	public BspSurface Cut( BspSurface whole )
	{
		var left = new BspSurface { Material = whole.Material, IsFlat = whole.IsFlat };

		if ( FindFront( whole ) is not { } front )
			return left;

		var up = Vector.Normalize( Vector.Cross( FindAcross(), -Normal ) );
		var (width, height) = (FindAcross() * PanelWidth, up * PanelHeight);

		for ( var i = 0; i < Wide * High; i++ )
		{
			var (x, y) = (i % Wide, i / Wide);
			var corner = Corner + width * x + height * y;
			Vector[] corners = [corner, corner + width, corner + width + height, corner + height];

			if ( Has( x, y ) )
			{
				Add( left, front, corners[0], corners[1], corners[2] );
				Add( left, front, corners[0], corners[2], corners[3] );
				continue;
			}

			(int X, int Y)[] neighbours = [(x, y - 1), (x + 1, y), (x, y + 1), (x - 1, y)];

			for ( var side = 0; side < neighbours.Length; side++ )
			{
				if ( Has( neighbours[side].X, neighbours[side].Y ) )
					AddTeeth( left, front, corners[side], corners[(side + 1) % 4], corner + (width + height) / 2, new Random( i * 4 + side ) );
			}
		}

		return left;
	}

	// returns the way the panels are counted in, which is to the right for who looks against the normal
	private Vector FindAcross()
	{
		var across = Vector.Cross( Vector.UnitZ, Normal );
		return across.LengthSquared() < 0.001f ? -Vector.UnitY : Vector.Normalize( across );
	}

	// adds the jagged edge a missing panel leaves on one of its sides
	private void AddTeeth( BspSurface left, BspVertex[] front, Vector start, Vector end, Vector middle, Random random )
	{
		var from = start;

		for ( var i = 1; i <= TEETH; i++ )
		{
			var share = i == TEETH ? 1 : (i + (random.NextSingle() - 0.5f) * UNEVENNESS) / TEETH;
			var to = Vector.Lerp( start, end, share );
			var root = Vector.Lerp( from, to, random.NextSingle() );
			var tip = Vector.Lerp( root, middle, SHORTEST + (LONGEST - SHORTEST) * random.NextSingle() * random.NextSingle() );
			Add( left, front, from, to, tip );
			from = to;
		}
	}

	private void Add( BspSurface left, BspVertex[] front, Vector a, Vector b, Vector c )
	{
		foreach ( var side in new[] { 1, -1 } )
		{
			foreach ( var place in side == 1 ? new[] { a, b, c } : [a, c, b] )
			{
				left.Indices.Add( left.Vertices.Count );
				left.Vertices.Add( Extend( front, place ) with { Normal = Normal * side } );
			}
		}
	}

	// returns a triangle of the surface that faces the way the window does
	private BspVertex[] FindFront( BspSurface whole )
	{
		return whole.Indices.Chunk( 3 ).Select( corners => corners.Select( i => whole.Vertices[i] ).ToArray() )
			.Where( corners => MathF.Abs( Vector.Dot( corners[0].Normal, Normal ) ) > 0.9f )
			.OrderByDescending( corners => Vector.Cross( corners[1].Position - corners[0].Position, corners[2].Position - corners[0].Position ).LengthSquared() )
			.FirstOrDefault();
	}

	// returns a point of a triangle's plane with the texture and light coordinates it would have there
	private static BspVertex Extend( BspVertex[] corners, Vector place )
	{
		var (a, b, c) = (corners[0], corners[1], corners[2]);
		var (along, aside, to) = (b.Position - a.Position, c.Position - a.Position, place - a.Position);
		var area = Vector.Cross( along, aside );
		var size = area.LengthSquared();
		var second = Vector.Dot( Vector.Cross( to, aside ), area ) / size;
		var third = Vector.Dot( Vector.Cross( along, to ), area ) / size;

		float Mix( Func<BspVertex, float> read )
		{
			return read( a ) + (read( b ) - read( a )) * second + (read( c ) - read( a )) * third;
		}

		return a with { Position = place, U = Mix( v => v.U ), V = Mix( v => v.V ), LightU = Mix( v => v.LightU ), LightV = Mix( v => v.LightV ) };
	}
}
