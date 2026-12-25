using System;
using Vector = System.Numerics.Vector3;

// the light in a box of open space, at places spread evenly over it
public sealed class ProbeGrid
{
	public const int SIDES = 6;

	private const int MOST_PER_SIDE = 256;

	// how many probes along each side change together, and the least light worth changing them for
	private const int PART = 16;
	private const float LEAST_CHANGE = 0.01f;

	// towards +x, +y, +z, -x, -y and -z
	public static readonly Vector[] AXES = [Vector.UnitX, Vector.UnitY, Vector.UnitZ, -Vector.UnitX, -Vector.UnitY, -Vector.UnitZ];

	private readonly Vector[] cubes;
	private readonly Dictionary<int, Vector[]> changing;
	private readonly bool[] is_open;

	// the box, and how many probes there are along each side
	public Vector Low { get; }
	public Vector High { get; }
	public (int X, int Y, int Z) Counts { get; }
	public int Count => is_open.Length;

	// makes a dark grid with probes as far apart as given, or further if that is too many, for lamps with these changing styles
	public ProbeGrid( Vector low, Vector high, float spacing, int most, IEnumerable<int> styles )
	{
		(Low, High) = (low, high);
		var size = high - low;
		spacing = MathF.Max( spacing, MathF.Cbrt( size.X * size.Y * size.Z / most ) );
		Counts = (CountSide( size.X, spacing ), CountSide( size.Y, spacing ), CountSide( size.Z, spacing ));
		is_open = new bool[Counts.X * Counts.Y * Counts.Z];
		cubes = new Vector[is_open.Length * SIDES];
		changing = styles.ToDictionary( style => style, _ => new Vector[cubes.Length] );
	}

	public bool Contains( Vector point )
	{
		return Vector.Clamp( point, Low, High ) == point;
	}

	public Vector GetProbe( int index )
	{
		var place = new Vector( index % Counts.X, index / Counts.X % Counts.Y, index / Counts.X / Counts.Y ) + new Vector( 0.5f );
		return Low + place * (High - Low) / new Vector( Counts.X, Counts.Y, Counts.Z );
	}

	// marks a probe as one that is not inside a wall
	public void Open( int index )
	{
		is_open[index] = true;
	}

	// returns the light of a style that reaches a probe from each side, where styles that never change share one
	public Span<Vector> GetCube( int index, int style = 0 )
	{
		return changing.GetValueOrDefault( style, cubes ).AsSpan( index * SIDES, SIDES );
	}

	// returns the light that always reaches the probes, all of them towards one side after another
	public Vector[] GetSlices()
	{
		return Enumerable.Range( 0, cubes.Length ).Select( i => cubes[i % Count * SIDES + i / Count] ).ToArray();
	}

	// gives the probes inside walls the light of those next to them, once all the others are done
	public void FillClosedProbes()
	{
		var waiting = Enumerable.Range( 0, Count ).Where( i => !is_open[i] ).ToList();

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

	// returns the boxes of probes that lamps which flicker or get switched shine on, where the sides follow each other upwards
	public List<LightPart> FindParts()
	{
		var parts = new Dictionary<(int X, int Y, int Z), LightPart>();

		foreach ( var (style, light) in changing )
		{
			for ( var i = 0; i < light.Length; i++ )
			{
				var (probe, side) = (i / SIDES, i % SIDES);
				var (x, y, z) = (probe % Counts.X, probe / Counts.X % Counts.Y, probe / Counts.X / Counts.Y);
				var place = (X: x - x % PART, Y: y - y % PART, Z: z - z % PART + side * Counts.Z);

				if ( light[i].X + light[i].Y + light[i].Z < LEAST_CHANGE )
					continue;

				if ( !parts.TryGetValue( place, out var part ) )
					part = parts[place] = new LightPart( place, (Math.Min( PART, Counts.X - place.X ), Math.Min( PART, Counts.Y - place.Y ), Math.Min( PART, Counts.Z - (z - z % PART) )) );

				part.GetLayer( style )[(z % PART * part.Size.Y + y % PART) * part.Size.X + x % PART] = light[i];
			}
		}

		return parts.Values.ToList();
	}

	// returns the light that always reaches a surface, blended from the probes around it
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

	private bool FillFromNeighbours( int index )
	{
		var (x, y, z) = (index % Counts.X, index / Counts.X % Counts.Y, index / Counts.X / Counts.Y);
		var open = AXES.Select( axis => (X: x + (int)axis.X, Y: y + (int)axis.Y, Z: z + (int)axis.Z) )
			.Where( near => near.X >= 0 && near.Y >= 0 && near.Z >= 0 && near.X < Counts.X && near.Y < Counts.Y && near.Z < Counts.Z )
			.Select( near => GetIndex( near.X, near.Y, near.Z ) )
			.Where( near => is_open[near] )
			.ToList();

		foreach ( var light in changing.Values.Append( cubes ) )
		{
			for ( var side = 0; side < SIDES; side++ )
			{
				light[index * SIDES + side] = open.Aggregate( Vector.Zero, ( sum, near ) => sum + light[near * SIDES + side] ) / Math.Max( 1, open.Count );
			}
		}

		return open.Count > 0;
	}

	private int GetIndex( int x, int y, int z )
	{
		return (z * Counts.Y + y) * Counts.X + x;
	}

	private static int CountSide( float size, float spacing )
	{
		return Math.Clamp( (int)MathF.Round( size / spacing ), 1, MOST_PER_SIDE );
	}
}
