using System;
using Vector = System.Numerics.Vector3;

// works out the light in a map's open space from the light on its surfaces, and takes the sun out of that so it can be shown live
public sealed class MapLighting
{
	public const int SIDES = 6;

	private const int SOLID = 0x1;
	private const int RAYS = 64;
	private const float FURTHEST = 32768;
	private const float SPACING = 96;
	private const int MOST_PROBES = 120000;
	private const int MOST_PER_SIDE = 256;
	private const float OUTLIERS = 0.002f;
	private const float LEAST_LIGHT = 0.002f;
	private const float SURFACE_GAP = 1;

	// how much of the light bounced towards a surface is always left on it once the sun is taken away
	private const float SHADE = 0.8f;

	private static readonly Vector[] DIRECTIONS = Enumerable.Range( 0, RAYS ).Select( SpreadOut ).ToArray();
	private static readonly Vector[] AXES = [Vector.UnitX, Vector.UnitY, Vector.UnitZ, -Vector.UnitX, -Vector.UnitY, -Vector.UnitZ];

	private readonly BspLightmap lightmap;
	private readonly BspCollision collision;
	private readonly List<BspLitTriangle> triangles;
	private readonly RayTree tree;
	private readonly List<BspLight> lamps;
	private readonly BspLight sun;
	private readonly Vector sky;
	private readonly Vector[] cubes;
	private readonly bool[] is_open;

	// the box the probes fill, and how many there are along each side
	public Vector Low { get; }
	public Vector High { get; }
	public (int X, int Y, int Z) Counts { get; }
	public int ProbeCount => Counts.X * Counts.Y * Counts.Z;

	// the light that reaches each probe towards +x, +y, +z, -x, -y and -z
	public IReadOnlyList<Vector> Cubes => cubes;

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
		(Low, High) = (new Vector( low_x, low_y, low_z ), new Vector( high_x, high_y, high_z ));

		// room for what stands on the highest surface
		(Low, High) = (Low - new Vector( SPACING / 2 ), High + new Vector( SPACING ));
		Counts = CountProbes( High - Low );
		cubes = new Vector[ProbeCount * SIDES];
		is_open = new bool[ProbeCount];
	}

	// works out the light at some of the probes, which can be done on many threads at once
	public void LightProbes( int first, int count )
	{
		for ( var i = first; i < first + count; i++ )
		{
			var point = GetProbe( i );
			is_open[i] = (collision.GetContents( point ) & SOLID) == 0 && LightProbe( point, cubes.AsSpan( i * SIDES, SIDES ) );
		}
	}

	// returns how far the space around a point reaches along each axis, but not past the map's probes
	public (Vector Low, Vector High) FindWalls( Vector point )
	{
		var (low, high) = (point, point);

		foreach ( var axis in AXES )
		{
			var end = point + axis * (tree.Trace( point, axis, FURTHEST )?.Distance ?? 0);
			(low, high) = (Vector.Min( low, end ), Vector.Max( high, end ));
		}

		return (Vector.Max( low, Vector.Min( Low, point ) ), Vector.Min( high, Vector.Max( High, point ) ));
	}

	// gives the probes inside walls the light of those next to them, once all the others are done
	public void FillClosedProbes()
	{
		var waiting = Enumerable.Range( 0, ProbeCount ).Where( i => !is_open[i] ).ToList();

		while ( waiting.Count > 0 )
		{
			var filled = waiting.Where( FillFromNeighbours ).ToList();

			if ( filled.Count == 0 )
				return;

			// only now, so light spreads by one step at a time
			foreach ( var i in filled )
			{
				is_open[i] = true;
			}

			waiting.RemoveAll( i => is_open[i] );
		}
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

	// returns the light bounced towards a surface, blended from the probes around it
	public Vector GetLight( Vector point, Vector normal )
	{
		var size = (High - Low) / new Vector( Counts.X, Counts.Y, Counts.Z );
		var place = Vector.Clamp( (point - Low) / size - new Vector( 0.5f ), Vector.Zero, new Vector( Counts.X - 1, Counts.Y - 1, Counts.Z - 1 ) );
		var (x, y, z) = ((int)place.X, (int)place.Y, (int)place.Z);
		var part = place - new Vector( x, y, z );
		var light = Vector.Zero;

		for ( var i = 0; i < 8; i++ )
		{
			var (right, back, up) = (i & 1, i >> 1 & 1, i >> 2);
			var weight = (right == 1 ? part.X : 1 - part.X) * (back == 1 ? part.Y : 1 - part.Y) * (up == 1 ? part.Z : 1 - part.Z);

			if ( weight <= 0 )
				continue;

			var probe = GetIndex( x + right, y + back, z + up ) * SIDES;
			var square = normal * normal * weight;
			light += cubes[probe + (normal.X < 0 ? 3 : 0)] * square.X + cubes[probe + (normal.Y < 0 ? 4 : 1)] * square.Y + cubes[probe + (normal.Z < 0 ? 5 : 2)] * square.Z;
		}

		return light;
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

	// works out the light at a point, and returns false if it is outside the map or in a wall
	private bool LightProbe( Vector point, Span<Vector> cube )
	{
		Span<float> weights = stackalloc float[SIDES];
		var behind = 0;

		foreach ( var direction in DIRECTIONS )
		{
			var light = LookAt( point, direction, ref behind );

			for ( var side = 0; side < SIDES; side++ )
			{
				var weight = MathF.Max( 0, Vector.Dot( AXES[side], direction ) );
				cube[side] += light * weight;
				weights[side] += weight;
			}
		}

		if ( behind > RAYS / 4 )
			return false;

		for ( var side = 0; side < SIDES; side++ )
		{
			cube[side] /= weights[side];
		}

		foreach ( var lamp in lamps )
		{
			var light = lamp.LightAt( point, out var towards );

			if ( light.X + light.Y + light.Z < LEAST_LIGHT || lightmap.IsDark( lamp.Style ) )
				continue;

			if ( tree.Trace( point, towards, Vector.Distance( point, lamp.Origin ) - SURFACE_GAP ) is not null )
				continue;

			for ( var side = 0; side < SIDES; side++ )
			{
				cube[side] += light * MathF.Max( 0, Vector.Dot( AXES[side], towards ) );
			}
		}

		return true;
	}

	// returns the light that comes from a direction, counting the surfaces seen from behind
	private Vector LookAt( Vector point, Vector direction, ref int behind )
	{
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
		var place = Math.Clamp( (int)v, 0, lightmap.Height - 1 ) * lightmap.Width + Math.Clamp( (int)u, 0, lightmap.Width - 1 );
		return (lightmap.Light[place] + lightmap.Sun[place]) * triangle.Colour;
	}

	private bool FillFromNeighbours( int index )
	{
		var x = index % Counts.X;
		var y = index / Counts.X % Counts.Y;
		var z = index / Counts.X / Counts.Y;
		var found = 0;
		var cube = cubes.AsSpan( index * SIDES, SIDES );
		cube.Clear();

		foreach ( var axis in AXES )
		{
			var (i, j, k) = (x + (int)axis.X, y + (int)axis.Y, z + (int)axis.Z);

			if ( i < 0 || j < 0 || k < 0 || i >= Counts.X || j >= Counts.Y || k >= Counts.Z || !is_open[GetIndex( i, j, k )] )
				continue;

			found++;

			for ( var side = 0; side < SIDES; side++ )
			{
				cube[side] += cubes[GetIndex( i, j, k ) * SIDES + side];
			}
		}

		for ( var side = 0; side < SIDES && found > 0; side++ )
		{
			cube[side] /= found;
		}

		return found > 0;
	}

	private int GetIndex( int x, int y, int z )
	{
		return (z * Counts.Y + y) * Counts.X + x;
	}

	private Vector GetProbe( int index )
	{
		var place = new Vector( index % Counts.X, index / Counts.X % Counts.Y, index / Counts.X / Counts.Y ) + new Vector( 0.5f );
		return Low + place * (High - Low) / new Vector( Counts.X, Counts.Y, Counts.Z );
	}

	// returns where nearly everything is along an axis, so single things far away do not spread the probes thin
	private static (float Low, float High) FindSpan( IEnumerable<float> places )
	{
		var sorted = places.Order().ToList();
		var outside = (int)(sorted.Count * OUTLIERS);
		return sorted.Count == 0 ? (0, 1) : (sorted[outside], sorted[sorted.Count - 1 - outside]);
	}

	// returns how many probes fit along each side, further apart in maps too large for the usual distance
	private static (int X, int Y, int Z) CountProbes( Vector size )
	{
		var spacing = MathF.Max( SPACING, MathF.Cbrt( size.X * size.Y * size.Z / MOST_PROBES ) );
		return (Count( size.X, spacing ), Count( size.Y, spacing ), Count( size.Z, spacing ));
	}

	private static int Count( float size, float spacing )
	{
		return Math.Clamp( (int)MathF.Round( size / spacing ), 1, MOST_PER_SIDE );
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
