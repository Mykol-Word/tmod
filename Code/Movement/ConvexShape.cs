using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

// a solid bounded by planes that a moving box can hit
public sealed class ConvexShape
{
	// source keeps things this far apart
	private const float GAP = 0.03125f;
	private const float MODEL_MARGIN = 0.25f + GAP;

	private readonly record struct Side( Vector Normal, float Distance, int Surface = MoveTrace.NO_SURFACE );

	private readonly Side[] sides;

	// the only side something can be hit from, or none
	private Vector front;

	private bool IsFlat => front != Vector.Zero;

	public Vector Low { get; }
	public Vector High { get; }

	private ConvexShape( List<Side> sides, Vector low, Vector high )
	{
		this.sides = sides.ToArray();
		Low = low;
		High = high;
	}

	// returns a brush from its planes with the number of what covers each, whose bounds follow from those that face along an axis
	public static ConvexShape FromPlanes( IEnumerable<(Vector Normal, float Distance, int Surface)> planes )
	{
		var sides = planes.Select( plane => new Side( plane.Normal, plane.Distance, plane.Surface ) ).ToList();
		var low = new Vector( float.MinValue );
		var high = new Vector( float.MaxValue );

		foreach ( var (normal, distance, _) in sides )
		{
			for ( var axis = 0; axis < 3; axis++ )
			{
				if ( normal[axis] == 1 )
					high[axis] = MathF.Min( high[axis], distance );
				else if ( normal[axis] == -1 )
					low[axis] = MathF.Max( low[axis], -distance );
			}
		}

		return new ConvexShape( sides, low, high );
	}

	// returns one triangle of terrain, which only stops what comes from its front, with the number of what covers it, or null if it has no area
	public static ConvexShape FromTriangle( Vector a, Vector b, Vector c, int surface )
	{
		var normal = Vector.Cross( b - a, c - a );

		if ( normal.LengthSquared() < 0.001f )
			return null;

		var corners = new[] { a, b, c };
		var directions = new List<Vector> { Vector.Normalize( normal ), -Vector.Normalize( normal ) };

		// a box can also touch a triangle edge to edge
		foreach ( var edge in new[] { b - a, c - b, a - c } )
		{
			foreach ( var axis in new[] { Vector.UnitX, Vector.UnitY, Vector.UnitZ } )
			{
				var across = Vector.Cross( edge, axis );

				if ( across.LengthSquared() > 0.001f )
					directions.AddRange( [Vector.Normalize( across ), -Vector.Normalize( across )] );
			}
		}

		var shape = FromCorners( corners, directions, surface );
		shape.front = directions[0];
		return shape;
	}

	// returns a solid from its corners and the triangles between them, placed in the world
	public static ConvexShape FromHull( IReadOnlyList<Vector> corners, IReadOnlyList<int> triangles, Vector position, Quaternion rotation, float scale )
	{
		var placed = corners.Select( corner => position + Vector.Transform( corner * scale, rotation ) ).ToArray();
		var middle = placed.Aggregate( Vector.Zero, ( sum, corner ) => sum + corner ) / placed.Length;
		var directions = new List<Vector>();

		for ( var i = 0; i + 2 < triangles.Count; i += 3 )
		{
			var corner = placed[triangles[i]];
			var normal = Vector.Cross( placed[triangles[i + 1]] - corner, placed[triangles[i + 2]] - corner );

			if ( normal.LengthSquared() < 0.0001f )
				continue;

			normal = Vector.Normalize( normal );
			directions.Add( Vector.Dot( normal, corner - middle ) < 0 ? -normal : normal );
		}

		return FromCorners( placed, directions );
	}

	// returns the solid inside the box source gives for a model, which it makes a little larger
	public static ConvexShape FromModelBox( Vector low, Vector high, Vector position, Quaternion rotation )
	{
		var middle = (low + high) / 2;
		return FromBox( Vector.Min( middle, low + new Vector( MODEL_MARGIN ) ), Vector.Max( middle, high - new Vector( MODEL_MARGIN ) ), position, rotation );
	}

	// returns a box placed in the world
	public static ConvexShape FromBox( Vector low, Vector high, Vector position, Quaternion rotation )
	{
		var corners = Enumerable.Range( 0, 8 ).Select( i => position + Vector.Transform( new Vector( (i & 1) == 0 ? low.X : high.X, (i & 2) == 0 ? low.Y : high.Y, (i & 4) == 0 ? low.Z : high.Z ), rotation ) ).ToArray();
		var directions = new[] { Vector.UnitX, Vector.UnitY, Vector.UnitZ }.Select( axis => Vector.Transform( axis, rotation ) );
		return FromCorners( corners, directions.SelectMany( direction => new[] { direction, -direction } ) );
	}

	// returns the space all corners share along every direction, including the world's axes
	private static ConvexShape FromCorners( Vector[] corners, IEnumerable<Vector> directions, int surface = MoveTrace.NO_SURFACE )
	{
		var axes = new[] { Vector.UnitX, -Vector.UnitX, Vector.UnitY, -Vector.UnitY, Vector.UnitZ, -Vector.UnitZ };
		var sides = directions.Concat( axes ).Distinct().Select( direction => new Side( direction, corners.Max( corner => Vector.Dot( corner, direction ) ), surface ) ).ToList();
		return new ConvexShape( sides, corners.Aggregate( Vector.Min ), corners.Aggregate( Vector.Max ) );
	}

	// returns true if the shape is within a box
	public bool Overlaps( Vector low, Vector high )
	{
		return Low.X <= high.X && High.X >= low.X && Low.Y <= high.Y && High.Y >= low.Y && Low.Z <= high.Z && High.Z >= low.Z;
	}

	// returns true if the path of a box, given by its middle and half its size, comes near another box
	public static bool Crosses( Vector start, Vector end, Vector half, Vector low, Vector high )
	{
		var way = end - start;
		var (enter, leave) = (0f, 1f);
		low -= half + Vector.One;
		high += half + Vector.One;

		for ( var axis = 0; axis < 3; axis++ )
		{
			if ( way[axis] == 0 )
			{
				if ( start[axis] < low[axis] || start[axis] > high[axis] )
					return false;

				continue;
			}

			var (near, far) = ((low[axis] - start[axis]) / way[axis], (high[axis] - start[axis]) / way[axis]);
			enter = MathF.Max( enter, MathF.Min( near, far ) );
			leave = MathF.Min( leave, MathF.Max( near, far ) );
		}

		return enter <= leave;
	}

	// shortens the path of a box, given by its middle and half its size, if the shape is in the way
	public void Clip( ref MoveTrace trace, Vector start, Vector end, Vector half )
	{
		if ( Vector.Dot( end - start, front ) > 0 )
			return;

		// source lets thin rays reach terrain itself, and what is flat would be left before it is reached
		var gap_before = IsFlat && half == Vector.Zero ? 0 : GAP;
		var gap_after = IsFlat ? -GAP : GAP;

		var enter = float.MinValue;
		var leave = 1f;
		var hit = default( Side );
		var starts_out = false;
		var gets_out = false;

		foreach ( var side in sides )
		{
			var distance = side.Distance + Vector.Dot( Vector.Abs( side.Normal ), half );
			var from = Vector.Dot( start, side.Normal ) - distance;
			var to = Vector.Dot( end, side.Normal ) - distance;

			if ( from > 0 )
			{
				starts_out = true;

				if ( to > 0 )
					return;
			}
			else if ( to > 0 )
			{
				gets_out = true;
			}
			else
			{
				continue;
			}

			if ( from > to )
			{
				var fraction = MathF.Max( 0, from - gap_before ) / (from - to);

				if ( fraction > enter )
				{
					enter = fraction;
					hit = side;
				}
			}
			else
			{
				leave = MathF.Min( leave, (from + gap_after) / (from - to) );
			}
		}

		if ( !starts_out )
		{
			trace.IsStuck = true;

			if ( !gets_out )
			{
				trace.IsBuried = true;
				trace.Fraction = 0;
			}

			return;
		}

		if ( enter >= leave || enter == float.MinValue || enter >= trace.Fraction )
			return;

		trace.Fraction = enter;
		trace.Normal = hit.Normal;
		trace.Surface = hit.Surface;
		trace.IsTerrain = IsFlat;
	}
}
