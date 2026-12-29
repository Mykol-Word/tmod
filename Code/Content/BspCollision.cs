using System;
using System.IO;
using Vector = System.Numerics.Vector3;

// what of a map stops players, which is not always what can be seen
public sealed class BspCollision
{
	private const int PLANE_SIZE = 20;
	private const int NODE_SIZE = 32;
	private const int BRUSH_SIZE = 12;
	private const int SIDE_SIZE = 8;
	private const int MODEL_SIZE = 48;
	private const int WATER = 0x20 | 0x10;
	private const int AREA_PORTAL = 0x8000;

	// brushes with a slanted side have no end where nothing faces straight along an axis
	private const float LARGEST = 100000;

	// solid, window, grate, moving parts, clips and npcs
	public const int SOLID = 0x1;
	private const int BLOCKS_PLAYERS = 0x1 | 0x2 | 0x8 | 0x4000 | 0x10000 | 0x2000000;

	// how many triangles of terrain are looked at together
	private const int PIECE = 16;

	// a few triangles of terrain next to each other, which are only looked at near them
	private sealed record Terrain( ConvexShape[] Triangles, Vector Low, Vector High );

	// a part of a path that has yet to be followed below a node, as fractions of the whole
	private readonly record struct Stretch( int Node, float From, float To );

	// where the space below it is divided, and what is in front of that and behind
	private readonly record struct Node( Vector Normal, float Distance, int Front, int Back );

	private readonly ByteView planes;
	private readonly Node[] nodes;
	private readonly ByteView leaves;
	private readonly Stack<Stretch> waiting = new();
	private readonly ByteView leaf_brushes;
	private readonly ByteView models;
	private readonly int leaf_size;
	private readonly ConvexShape[] brushes;
	private readonly int[] contents;
	private readonly int[] seen;
	private readonly BoxGrid<Terrain> terrain = new();
	private int search;

	// what covers the map's surfaces, by the numbers traces have
	public IReadOnlyList<BspCover> Covers { get; }

	public BspCollision( byte[] planes, byte[] nodes, byte[] leaves, int leaf_size, byte[] leaf_brushes, byte[] brushes, byte[] sides, byte[] models, IEnumerable<(Vector[] Corners, int Surface)> terrain, IReadOnlyList<BspCover> covers )
	{
		this.planes = new ByteView( planes );
		this.nodes = ReadNodes( new ByteView( nodes ) );
		this.leaves = new ByteView( leaves );
		this.leaf_brushes = new ByteView( leaf_brushes );
		this.models = new ByteView( models );
		this.leaf_size = leaf_size;
		Covers = covers;
		contents = ReadContents( new ByteView( brushes ) );
		this.brushes = ReadBrushes( new ByteView( brushes ), new ByteView( sides ) );
		seen = new int[this.brushes.Length];

		foreach ( var piece in terrain.SelectMany( MakeTerrain ) )
		{
			this.terrain.Add( piece, piece.Low, piece.High );
		}
	}

	// returns the box shaped bodies of water that are part of the world
	public IEnumerable<ConvexShape> FindPools()
	{
		return brushes.Where( ( brush, i ) => brush is not null && (contents[i] & WATER) != 0 && (brush.High - brush.Low).Length() < LARGEST && IsWater( (brush.Low + brush.High) / 2 ) );
	}

	// shortens the path of a box, given by its middle and half its size, if anything of the world with these contents is in the way
	public void Clip( ref MoveTrace trace, Vector start, Vector end, Vector half, int mask = BLOCKS_PLAYERS )
	{
		ClipModel( ref trace, start, end, half, 0, mask );

		if ( (mask & SOLID) == 0 )
			return;

		// what is behind the wall that was hit no longer matters
		var reach = Vector.Lerp( start, end, trace.Fraction );
		var low = Vector.Min( start, reach ) - half - Vector.One;
		var high = Vector.Max( start, reach ) + half + Vector.One;

		foreach ( var piece in terrain.FindAlong( start, reach, half + Vector.One ) )
		{
			foreach ( var triangle in piece.Triangles )
			{
				if ( triangle.Overlaps( low, high ) && ConvexShape.Crosses( start, end, half, triangle.Low, triangle.High ) )
					triangle.Clip( ref trace, start, end, half );
			}
		}
	}

	// does the same for one of the map's moving parts, with the path given relative to it
	public void ClipModel( ref MoveTrace trace, Vector start, Vector end, Vector half, int model, int mask = BLOCKS_PLAYERS )
	{
		search++;
		var low = Vector.Min( start, end ) - half - Vector.One;
		var high = Vector.Max( start, end ) + half + Vector.One;
		waiting.Clear();
		waiting.Push( new Stretch( models.Int( model * MODEL_SIZE + 36 ), 0, 1 ) );

		for ( var visited = 0; waiting.TryPop( out var stretch ); visited++ )
		{
			if ( visited > nodes.Length * 2 + 1 || stretch.Node >= nodes.Length )
				throw new InvalidDataException( "malformed map tree" );

			// nearer parts come first, so nothing after a hit can stop the box sooner
			if ( trace.Fraction < stretch.From )
				continue;

			if ( stretch.Node < 0 )
				ClipLeaf( ref trace, start, end, half, low, high, -1 - stretch.Node, mask );
			else
				Divide( stretch, start, end, half );
		}
	}

	// has the parts of a path on each side of a node followed next, the one it starts on first
	private void Divide( Stretch stretch, Vector start, Vector end, Vector half )
	{
		var node = nodes[stretch.Node];
		var reach = Vector.Dot( half + Vector.One, Vector.Abs( node.Normal ) );
		var from = Vector.Dot( start, node.Normal ) - node.Distance;
		var way = Vector.Dot( end - start, node.Normal );
		var (at_from, at_to) = (from + way * stretch.From, from + way * stretch.To);
		var front = new Stretch( node.Front, stretch.From, stretch.To );
		var back = new Stretch( node.Back, stretch.From, stretch.To );

		if ( at_from < -reach )
			front = front with { From = (-reach - from) / way };
		else if ( at_to < -reach )
			front = front with { To = (-reach - from) / way };

		if ( at_from > reach )
			back = back with { From = (reach - from) / way };
		else if ( at_to > reach )
			back = back with { To = (reach - from) / way };

		var is_in_front = at_from >= -reach || at_to >= -reach;
		var is_behind = at_from <= reach || at_to <= reach;

		if ( at_from >= 0 )
		{
			if ( is_behind )
				waiting.Push( back );

			if ( is_in_front )
				waiting.Push( front );
		}
		else
		{
			if ( is_in_front )
				waiting.Push( front );

			if ( is_behind )
				waiting.Push( back );
		}
	}

	// returns true if a point is in water or slime
	public bool IsWater( Vector point )
	{
		return (GetContents( point ) & WATER) != 0;
	}

	// returns what fills the space around a point, as flags
	public int GetContents( Vector point )
	{
		return FindLeaf( point ) is { } leaf ? leaves.Int( leaf * leaf_size ) : 0;
	}

	// returns the number of the part a point is in as visibility has it, or -1 if it is outside all
	public int GetPart( Vector point )
	{
		return FindLeaf( point ) is { } leaf ? GetLeafPart( leaf ) : -1;
	}

	// returns the number of the part a leaf belongs to as visibility has it, or -1 if it is outside all
	public int GetLeafPart( int leaf )
	{
		return leaves.Short( leaf * leaf_size + 4 );
	}

	private int? FindLeaf( Vector point )
	{
		var node = 0;

		// a well formed tree is never deeper than its node count
		for ( var i = 0; i <= nodes.Length && node >= 0; i++ )
		{
			node = Vector.Dot( point, nodes[node].Normal ) < nodes[node].Distance ? nodes[node].Back : nodes[node].Front;
		}

		return node < 0 ? -1 - node : null;
	}

	private void ClipLeaf( ref MoveTrace trace, Vector start, Vector end, Vector half, Vector low, Vector high, int leaf, int mask )
	{
		var first = leaves.UShort( leaf * leaf_size + 24 );
		var count = leaves.UShort( leaf * leaf_size + 26 );

		for ( var i = first; i < first + count; i++ )
		{
			var index = leaf_brushes.UShort( i * 2 );

			if ( index >= brushes.Length || seen[index] == search )
				continue;

			seen[index] = search;

			if ( (contents[index] & mask) != 0 && brushes[index] is { } brush && brush.Overlaps( low, high ) && ConvexShape.Crosses( start, end, half, brush.Low, brush.High ) )
				brush.Clip( ref trace, start, end, half );
		}
	}

	private Node[] ReadNodes( ByteView nodes )
	{
		return Enumerable.Range( 0, nodes.Length / NODE_SIZE ).Select( i =>
		{
			var (normal, distance) = ReadPlane( nodes.Int( i * NODE_SIZE ) );
			return new Node( normal, distance, nodes.Int( i * NODE_SIZE + 4 ), nodes.Int( i * NODE_SIZE + 8 ) );
		} ).ToArray();
	}

	private static int[] ReadContents( ByteView brushes )
	{
		return Enumerable.Range( 0, brushes.Length / BRUSH_SIZE ).Select( i => brushes.Int( i * BRUSH_SIZE + 8 ) ).ToArray();
	}

	// returns every brush, with null for those nothing touches
	private ConvexShape[] ReadBrushes( ByteView brushes, ByteView sides )
	{
		var shapes = new ConvexShape[brushes.Length / BRUSH_SIZE];

		for ( var i = 0; i < shapes.Length; i++ )
		{
			var first = brushes.Int( i * BRUSH_SIZE );
			var count = brushes.Int( i * BRUSH_SIZE + 4 );

			if ( (contents[i] & ~AREA_PORTAL) == 0 )
				continue;

			sides.Slice( first * SIDE_SIZE, count * SIDE_SIZE );
			shapes[i] = ConvexShape.FromPlanes( Enumerable.Range( first, count ).Select( side => ReadSide( sides, side * SIDE_SIZE ) ) );
		}

		return shapes;
	}

	private (Vector Normal, float Distance, int Surface) ReadSide( ByteView sides, int at )
	{
		var (normal, distance) = ReadPlane( sides.UShort( at ) );
		return (normal, distance, sides.Short( at + 2 ));
	}

	private (Vector Normal, float Distance) ReadPlane( int index )
	{
		return (planes.Vector( index * PLANE_SIZE ), planes.Float( index * PLANE_SIZE + 12 ));
	}

	// returns terrain in small pieces, from the corners of its triangles
	private static IEnumerable<Terrain> MakeTerrain( (Vector[] Corners, int Surface) terrain )
	{
		var corners = terrain.Corners;
		return Enumerable.Range( 0, corners.Length / 3 )
			.Select( i => ConvexShape.FromTriangle( corners[i * 3], corners[i * 3 + 1], corners[i * 3 + 2], terrain.Surface ) )
			.Where( shape => shape is not null )
			.Chunk( PIECE )
			.Select( piece => new Terrain( piece, piece.Select( shape => shape.Low ).Aggregate( Vector.Min ), piece.Select( shape => shape.High ).Aggregate( Vector.Max ) ) );
	}
}
