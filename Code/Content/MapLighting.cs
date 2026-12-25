using System;
using Vector = System.Numerics.Vector3;

// works out the light in a map's open space from the light on its surfaces, and takes the sun out of that so it can be shown live
public sealed class MapLighting
{
	private const int SOLID = 0x1;
	private const int RAYS = 64;
	private const float FURTHEST = 32768;
	private const float SPACING = 96;
	private const int MOST_PROBES = 200000;

	// how far apart floors have to be to get probes of their own, how much of the map such floors have at least,
	// and how many probes are left for the space between them
	private const float LEVEL_GAP = 2048;
	private const float LEAST_LEVEL = 0.02f;
	private const int MOST_BETWEEN = 20000;

	private const float OUTLIERS = 0.002f;
	private const float LEAST_LIGHT = 0.002f;
	private const float SURFACE_GAP = 1;

	// how much of the light bounced towards a surface is always left on it once the sun is taken away
	private const float SHADE = 0.8f;

	private static readonly Vector[] DIRECTIONS = Enumerable.Range( 0, RAYS ).Select( SpreadOut ).ToArray();

	private readonly BspLightmap lightmap;
	private readonly BspCollision collision;
	private readonly List<BspLitTriangle> triangles;
	private readonly RayTree tree;
	private readonly List<BspLight> lamps;
	private readonly BspLight sun;
	private readonly Vector sky;
	private readonly int[] changing;

	// the open space, the whole of it first and then each level of maps that have several
	public IReadOnlyList<ProbeGrid> Grids { get; }

	public MapLighting( BspFile file, BspCollision collision )
	{
		this.collision = collision;
		lightmap = file.Lightmap;
		triangles = file.GetLitTriangles();
		tree = new RayTree( triangles.SelectMany( triangle => new[] { triangle.A.Position, triangle.B.Position, triangle.C.Position } ).ToArray() );
		lamps = file.Lights.Where( light => light.Kind is BspLightKind.Surface or BspLightKind.Point or BspLightKind.Spot && !file.IsInSky( light.Origin ) ).ToList();
		sun = file.Lights.FirstOrDefault( light => light.Kind == BspLightKind.Sun );
		sky = file.Lights.FirstOrDefault( light => light.Kind == BspLightKind.Sky )?.Colour ?? Vector.Zero;

		var seen = triangles.Where( triangle => !triangle.IsSky && !file.IsInSky( triangle.A.Position + triangle.A.Normal ) ).Select( triangle => triangle.A.Position ).ToList();
		var (low_x, high_x) = FindSpan( seen.Select( point => point.X ) );
		var (low_y, high_y) = FindSpan( seen.Select( point => point.Y ) );
		var (low_z, high_z) = FindSpan( seen.Select( point => point.Z ) );
		changing = lamps.Select( lamp => lamp.Style ).Where( style => style < LightPattern.STYLES && lightmap.IsChanging( style ) )
			.Concat( lightmap.Parts.SelectMany( part => part.Layers.Keys ) )
			.Distinct()
			.ToArray();

		var levels = FindLevels( seen.Select( point => point.Z ).Where( height => height >= low_z && height <= high_z ).Order().ToList() );
		var height = levels.Sum( level => level.High - level.Low );
		var grids = new List<ProbeGrid> { MakeGrid( low_z, high_z, levels.Count > 1 ? MOST_BETWEEN : MOST_PROBES ) };

		if ( levels.Count > 1 )
			grids.AddRange( levels.Select( level => MakeGrid( level.Low, level.High, (int)(MOST_PROBES * (level.High - level.Low) / height) ) ) );

		Grids = grids;

		// with room for what stands on the highest surface
		ProbeGrid MakeGrid( float low, float high, int most )
		{
			return new ProbeGrid( new Vector( low_x, low_y, low ) - new Vector( SPACING / 2 ), new Vector( high_x, high_y, high ) + new Vector( SPACING ), SPACING, Math.Max( most, 1 ), changing );
		}
	}

	// works out the light at some of the probes, which can be done on many threads at once
	public void LightProbes( ProbeGrid grid, int first, int count )
	{
		for ( var i = first; i < first + count; i++ )
		{
			if ( (collision.GetContents( grid.GetProbe( i ) ) & SOLID) == 0 && LightProbe( grid, i ) )
				grid.Open( i );
		}
	}

	// returns how far the space around a point reaches along each axis, but not past the map
	public (Vector Low, Vector High) FindWalls( Vector point )
	{
		var (low, high) = (point, point);

		foreach ( var axis in ProbeGrid.AXES )
		{
			var end = point + axis * (tree.Trace( point, axis, FURTHEST )?.Distance ?? 0);
			(low, high) = (Vector.Min( low, end ), Vector.Max( high, end ));
		}

		return (Vector.Max( low, Vector.Min( Grids[0].Low, point ) ), Vector.Min( high, Vector.Max( Grids[0].High, point ) ));
	}

	// takes direct sunlight off a face, for maps that do not keep it apart
	public void RemoveSun( BspLightmap.Piece piece, Vector normal, Vector[] points )
	{
		if ( sun is null || lightmap.HasSunApart )
			return;

		var towards = -sun.Direction;
		var facing = Vector.Dot( normal, towards );

		if ( facing <= 0 )
			return;

		for ( var i = 0; i < points.Length; i++ )
		{
			var place = (piece.Y + i / piece.Width) * lightmap.Width + piece.X + i % piece.Width;
			var share = GetSunShare( piece, points, i, normal, towards );

			if ( share <= 0 )
				continue;

			var light = lightmap.Light[place];
			var least = Vector.Min( light, GetLight( points[i] + normal * SPACING / 4, normal ) * SHADE );
			lightmap.Light[place] = Vector.Max( light - sun.Colour * facing * share, least );
		}
	}

	// returns the light that always reaches a surface, from the level it is on
	private Vector GetLight( Vector point, Vector normal )
	{
		return (Grids.LastOrDefault( grid => grid.Contains( point ) ) ?? Grids[0]).GetLight( point, normal );
	}

	// returns how much of the sun a square of a face saw, from a point in each quarter of it
	private float GetSunShare( BspLightmap.Piece piece, Vector[] points, int index, Vector normal, Vector towards )
	{
		var column = index % piece.Width;
		var row = index / piece.Width;
		var point = points[index];
		var seen = 0;

		for ( var i = 0; i < 4; i++ )
		{
			var beside = points[row * piece.Width + Math.Clamp( column + (i % 2 == 0 ? -1 : 1), 0, piece.Width - 1 )];
			var above = points[Math.Clamp( row + (i < 2 ? -1 : 1), 0, piece.Height - 1 ) * piece.Width + column];
			var start = point + (beside - point) / 4 + (above - point) / 4 + normal * SURFACE_GAP;

			if ( tree.Trace( start, towards, FURTHEST ) is not { } hit || triangles[hit.Triangle].IsSky )
				seen++;
		}

		return seen / 4f;
	}

	// works out the light at a probe, and returns false if it is outside the map or in a wall
	private bool LightProbe( ProbeGrid grid, int index )
	{
		var point = grid.GetProbe( index );
		var cube = grid.GetCube( index );
		Span<float> weights = stackalloc float[ProbeGrid.SIDES];
		var behind = 0;

		foreach ( var direction in DIRECTIONS )
		{
			var light = LookAt( point, direction, ref behind, out var place, out var colour );

			AddLight( cube, light, direction );

			for ( var side = 0; side < ProbeGrid.SIDES; side++ )
			{
				weights[side] += MathF.Max( 0, Vector.Dot( ProbeGrid.AXES[side], direction ) );
			}

			foreach ( var style in changing )
			{
				if ( lightmap.GetLight( style, place ) is var changed && changed != Vector.Zero )
					AddLight( grid.GetCube( index, style ), changed * colour, direction );
			}
		}

		if ( behind > RAYS / 4 )
			return false;

		for ( var side = 0; side < ProbeGrid.SIDES; side++ )
		{
			cube[side] /= weights[side];

			foreach ( var style in changing )
			{
				grid.GetCube( index, style )[side] /= weights[side];
			}
		}

		foreach ( var lamp in lamps )
		{
			var light = lamp.LightAt( point, out var towards );

			if ( light.X + light.Y + light.Z < LEAST_LIGHT || lamp.Style >= LightPattern.STYLES )
				continue;

			if ( tree.Trace( point, towards, Vector.Distance( point, lamp.Origin ) - SURFACE_GAP ) is not null )
				continue;

			AddLight( grid.GetCube( index, lamp.Style ), light, towards );
		}

		return true;
	}

	// adds light from a direction to the sides that face it
	private static void AddLight( Span<Vector> cube, Vector light, Vector towards )
	{
		for ( var side = 0; side < ProbeGrid.SIDES; side++ )
		{
			cube[side] += light * MathF.Max( 0, Vector.Dot( ProbeGrid.AXES[side], towards ) );
		}
	}

	// returns the light that always comes from a direction and the place and colour of what is there, counting the surfaces seen from behind
	private Vector LookAt( Vector point, Vector direction, ref int behind, out int place, out Vector colour )
	{
		(place, colour) = (0, Vector.Zero);

		if ( tree.Trace( point, direction, FURTHEST ) is not { } hit )
		{
			behind++;
			return Vector.Zero;
		}

		var triangle = triangles[hit.Triangle];

		if ( triangle.IsSky )
			return sky;

		if ( Vector.Dot( triangle.A.Normal, direction ) > 0 )
		{
			behind++;
			return Vector.Zero;
		}

		var first = 1 - hit.Second - hit.Third;
		var u = triangle.A.LightU * first + triangle.B.LightU * hit.Second + triangle.C.LightU * hit.Third;
		var v = triangle.A.LightV * first + triangle.B.LightV * hit.Second + triangle.C.LightV * hit.Third;
		place = Math.Clamp( (int)v, 0, lightmap.Height - 1 ) * lightmap.Width + Math.Clamp( (int)u, 0, lightmap.Width - 1 );
		colour = triangle.Colour;
		return (lightmap.Light[place] + lightmap.Sun[place]) * colour;
	}

	// returns where nearly everything is along an axis, so single things far away do not spread the probes thin
	private static (float Low, float High) FindSpan( IEnumerable<float> places )
	{
		var sorted = places.Order().ToList();
		var outside = (int)(sorted.Count * OUTLIERS);
		return sorted.Count == 0 ? (0, 1) : (sorted[outside], sorted[sorted.Count - 1 - outside]);
	}

	// returns from where to where there are surfaces, from sorted heights, leaving out what is hardly there
	private static List<(float Low, float High)> FindLevels( List<float> heights )
	{
		var levels = new List<(float Low, float High)>();
		var start = 0;

		for ( var i = 1; i <= heights.Count; i++ )
		{
			if ( i < heights.Count && heights[i] - heights[i - 1] < LEVEL_GAP )
				continue;

			if ( i - start > heights.Count * LEAST_LEVEL )
				levels.Add( (heights[start], heights[i - 1]) );

			start = i;
		}

		return levels;
	}

	// returns one of many directions spread evenly over a ball
	private static Vector SpreadOut( int index )
	{
		var up = 1 - 2 * (index + 0.5f) / RAYS;
		var turn = MathF.PI * (3 - MathF.Sqrt( 5 )) * index;
		var side = MathF.Sqrt( 1 - up * up );
		return new Vector( MathF.Cos( turn ) * side, MathF.Sin( turn ) * side, up );
	}
}
