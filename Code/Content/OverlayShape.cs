using System;
using Vector = System.Numerics.Vector3;

// a flat picture with four corners that is laid over the surfaces behind it
public sealed class OverlayShape
{
	private static readonly int[][] HALVES = [[0, 1, 2], [0, 2, 3]];

	private readonly Vector[] corners;
	private readonly (float U, float V)[] places;
	private readonly Vector normal;
	private readonly float gap;

	// the places are where each corner is on the picture, and the gap keeps it in front of what it covers
	public OverlayShape( Vector[] corners, (float U, float V)[] places, Vector normal, float gap )
	{
		this.corners = corners;
		this.places = places;
		this.normal = normal;
		this.gap = gap;
	}

	// adds the parts of a surface's triangles that the picture covers to another surface
	public void Cover( BspSurface covered, BspSurface result )
	{
		for ( var i = 0; i < covered.Indices.Count; i += 3 )
		{
			foreach ( var half in HALVES )
			{
				Add( covered.Indices.GetRange( i, 3 ).Select( index => covered.Vertices[index] ).ToList(), half, result );
			}
		}
	}

	private void Add( List<BspVertex> piece, int[] half, BspSurface result )
	{
		var (a, b, c) = (corners[half[0]], corners[half[1]], corners[half[2]]);
		var area = Vector.Dot( Vector.Cross( b - a, c - a ), normal );

		if ( MathF.Abs( area ) < 0.001f )
			return;

		// how much each corner of the half weighs at a point, below zero past the side across from it
		float Weigh( Vector point, Vector start, Vector end ) => Vector.Dot( Vector.Cross( end - start, point - start ), normal ) / area;

		piece = Cut( piece, point => Weigh( point, b, c ) );
		piece = Cut( piece, point => Weigh( point, c, a ) );
		piece = Cut( piece, point => Weigh( point, a, b ) );

		var first_vertex = result.Vertices.Count;

		foreach ( var vertex in piece )
		{
			var (first, second, third) = (Weigh( vertex.Position, b, c ), Weigh( vertex.Position, c, a ), Weigh( vertex.Position, a, b ));

			result.Vertices.Add( vertex with
			{
				Position = vertex.Position + vertex.Normal * gap,
				U = places[half[0]].U * first + places[half[1]].U * second + places[half[2]].U * third,
				V = places[half[0]].V * first + places[half[1]].V * second + places[half[2]].V * third
			} );
		}

		for ( var i = 2; i < piece.Count; i++ )
		{
			result.Indices.AddRange( [first_vertex, first_vertex + i - 1, first_vertex + i] );
		}
	}

	// returns the part of an outline where the given function is not below zero
	private static List<BspVertex> Cut( List<BspVertex> piece, Func<Vector, float> measure )
	{
		var kept = new List<BspVertex>();

		for ( var i = 0; i < piece.Count; i++ )
		{
			var (current, next) = (piece[i], piece[(i + 1) % piece.Count]);
			var (near, far) = (measure( current.Position ), measure( next.Position ));

			if ( near >= 0 )
				kept.Add( current );

			if ( near < 0 != far < 0 )
				kept.Add( Blend( current, next, near / (near - far) ) );
		}

		return kept;
	}

	private static BspVertex Blend( BspVertex near, BspVertex far, float amount )
	{
		return near with
		{
			Position = Vector.Lerp( near.Position, far.Position, amount ),
			Normal = Vector.Lerp( near.Normal, far.Normal, amount ),
			LightU = near.LightU + (far.LightU - near.LightU) * amount,
			LightV = near.LightV + (far.LightV - near.LightV) * amount
		};
	}
}
