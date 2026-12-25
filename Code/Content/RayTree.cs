using System;
using Vector = System.Numerics.Vector3;

// finds the first of many triangles a ray meets, from any number of threads
public sealed class RayTree
{
	private const int LEAF_SIZE = 4;
	private const int DEEPEST = 64;
	private const float EPSILON = 1e-7f;

	// a box around triangles, or around two more boxes the first of which comes right after it
	private struct Node
	{
		public Vector Low;
		public Vector High;
		public int First;
		public int Count;
		public int Second;
	}

	// what a ray met, how far along it, and how close to the second and third corner
	public readonly record struct Hit( int Triangle, float Distance, float Second, float Third );

	private readonly Vector[] corners;
	private readonly int[] order;
	private readonly List<Node> nodes = new();

	// takes the three corners of each triangle in turn
	public RayTree( Vector[] corners )
	{
		this.corners = corners;
		order = Enumerable.Range( 0, corners.Length / 3 ).ToArray();
		var middles = order.Select( i => (corners[i * 3] + corners[i * 3 + 1] + corners[i * 3 + 2]) / 3 ).ToArray();

		if ( order.Length > 0 )
			Split( 0, order.Length, middles, 0 );
	}

	// returns what is met first within a distance, or nothing
	public Hit? Trace( Vector start, Vector direction, float furthest )
	{
		if ( nodes.Count == 0 )
			return null;

		var inverse = Vector.One / direction;
		Hit? best = null;
		Span<int> waiting = stackalloc int[DEEPEST * 2];
		var count = 0;
		waiting[count++] = 0;

		while ( count > 0 )
		{
			var index = waiting[--count];
			var node = nodes[index];

			if ( !Reaches( node, start, inverse, furthest ) )
				continue;

			if ( node.Count == 0 )
			{
				waiting[count++] = node.Second;
				waiting[count++] = index + 1;
				continue;
			}

			for ( var i = node.First; i < node.First + node.Count; i++ )
			{
				if ( Meet( order[i], start, direction, furthest ) is not { } hit )
					continue;

				best = hit;
				furthest = hit.Distance;
			}
		}

		return best;
	}

	// sorts triangles into two halves along the longest side of the box around them, and those again
	private int Split( int first, int count, Vector[] middles, int depth )
	{
		var low = new Vector( float.MaxValue );
		var high = new Vector( float.MinValue );

		for ( var i = first * 3; i < (first + count) * 3; i++ )
		{
			var corner = corners[order[i / 3] * 3 + i % 3];
			low = Vector.Min( low, corner );
			high = Vector.Max( high, corner );
		}

		var index = nodes.Count;
		var node = new Node { Low = low, High = high, First = first, Count = count };
		nodes.Add( node );

		if ( count <= LEAF_SIZE || depth >= DEEPEST )
			return index;

		var size = high - low;
		Comparison<int> compare = size.X > size.Y && size.X > size.Z ? ( a, b ) => middles[a].X.CompareTo( middles[b].X )
			: size.Y > size.Z ? ( a, b ) => middles[a].Y.CompareTo( middles[b].Y )
			: ( a, b ) => middles[a].Z.CompareTo( middles[b].Z );
		order.AsSpan( first, count ).Sort( compare );

		var half = count / 2;
		Split( first, half, middles, depth + 1 );
		node.Second = Split( first + half, count - half, middles, depth + 1 );
		node.Count = 0;
		nodes[index] = node;
		return index;
	}

	private static bool Reaches( in Node node, Vector start, Vector inverse, float furthest )
	{
		var a = (node.Low - start) * inverse;
		var b = (node.High - start) * inverse;
		var near = Vector.Min( a, b );
		var far = Vector.Max( a, b );
		var enter = MathF.Max( near.X, MathF.Max( near.Y, near.Z ) );
		var leave = MathF.Min( far.X, MathF.Min( far.Y, far.Z ) );
		return leave >= MathF.Max( enter, 0 ) && enter <= furthest;
	}

	private Hit? Meet( int triangle, Vector start, Vector direction, float furthest )
	{
		var corner = corners[triangle * 3];
		var second = corners[triangle * 3 + 1] - corner;
		var third = corners[triangle * 3 + 2] - corner;
		var side = Vector.Cross( direction, third );
		var scale = Vector.Dot( second, side );

		if ( MathF.Abs( scale ) < EPSILON )
			return null;

		var offset = start - corner;
		var u = Vector.Dot( offset, side ) / scale;

		if ( u < 0 || u > 1 )
			return null;

		var other = Vector.Cross( offset, second );
		var v = Vector.Dot( direction, other ) / scale;
		var distance = Vector.Dot( third, other ) / scale;
		return v < 0 || u + v > 1 || distance <= 0 || distance > furthest ? null : new Hit( triangle, distance, u, v );
	}
}
