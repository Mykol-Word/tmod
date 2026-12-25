using System;

// grows trees, bushes and hedges of any size, for the plants whose models are not here
public static class StandInPlants
{
	private const string TREE = "tree";
	private const string PINE = "pine";
	private const string BARE = "bare";
	private const string BUSH = "bush";
	private const string HEDGE = "hedge";

	private const int SEED = 7;
	private const int LIMB_SIDES = 8;
	private const float BARK_SIZE = 64f;

	// how thick a trunk is for its height, and how thin it and its branches end
	private const float TRUNK_WIDTH = 0.022f;
	private const float SMALLEST_TRUNK = 2f;
	private const float TAPER = 0.4f;
	private const float BRANCH_WIDTH = 0.35f;
	private const int BRANCHES = 14;

	private const float CROWN_START = 0.28f;
	private const int CROWN_CLUSTERS = 130;
	private const int BUSH_CLUSTERS = 45;

	private const int PINE_LAYERS = 18;
	private const int PINE_BRANCHES = 8;
	private const float PINE_START = 0.12f;
	private const float PINE_DROOP = 0.35f;

	private const float HEDGE_CLUSTER = 2.6f;
	private const float HEDGE_STEP = 14f;
	private const float HEDGE_LEAN = 0.6f;
	private const float HEDGE_CORE = 0.8f;
	private const int HEDGE_CLUSTERS = 700;

	private static readonly Color SHADE_COLOUR = new( 0.12f, 0.16f, 0.07f );

	// returns true if a shape in the table of stand-ins is a plant
	public static bool IsPlant( string shape )
	{
		return shape is TREE or PINE or BARE or BUSH or HEDGE;
	}

	// returns the part of a plant that stops things, or null if it has none
	public static BBox? GetTrunk( string shape, BBox box )
	{
		if ( shape == HEDGE )
			return box;

		if ( shape == BUSH )
			return null;

		var width = GetTrunkWidth( box );
		var foot = GetFoot( box );
		return new BBox( foot - new Vector3( width, width, 0 ), foot + new Vector3( width, width, box.Size.z ) );
	}

	// returns a plant that fills a box, or null if the shape is not a plant
	public static Model Build( string shape, BBox box )
	{
		if ( !IsPlant( shape ) )
			return null;

		var random = new Random( SEED );
		var wood = new List<SimpleVertex>();
		var leaves = new List<SimpleVertex>();
		var builder = Model.Builder.WithName( $"stand-in {shape}" );

		switch ( shape )
		{
			case TREE:
				GrowTree( random, box, wood, leaves );
				break;
			case PINE:
				GrowPine( random, box, wood, leaves );
				break;
			case BARE:
				GrowLimbs( random, box, new BBox( box.Mins + Vector3.Up * box.Size.z * CROWN_START, box.Maxs ), wood );
				break;
			case BUSH:
				AddCrown( random, new BBox( box.Mins.WithZ( box.Mins.z - box.Size.z * 0.5f ), box.Maxs ), BUSH_CLUSTERS, leaves );
				break;
			default:
				var core = BBox.FromPositionAndSize( box.Center, box.Size * HEDGE_CORE );
				builder.AddMesh( StandInShapes.MakeMesh( StandInMaterials.Plain( SHADE_COLOUR ), StandInShapes.GetCorners( StandInShapes.BOX, core ) ) );
				AddHedge( random, box, leaves );
				break;
		}

		if ( wood.Count > 0 )
			builder.AddMesh( MakeMesh( StandInMaterials.For( "bark" ), wood ) );

		if ( leaves.Count > 0 )
			builder.AddMesh( MakeMesh( StandInMaterials.For( shape == PINE ? "needles" : "leaves" ), leaves ) );

		if ( GetTrunk( shape, box ) is { } trunk )
		{
			var corners = StandInShapes.GetCorners( StandInShapes.BOX, trunk );
			builder.AddCollisionMesh( corners, Enumerable.Range( 0, corners.Count ).ToList() );
		}

		return builder.Create();
	}

	private static float GetTrunkWidth( BBox box )
	{
		return MathF.Max( SMALLEST_TRUNK, box.Size.z * TRUNK_WIDTH );
	}

	// returns where a plant comes out of the ground, which is where its model is placed unless that is at its side
	private static Vector3 GetFoot( BBox box )
	{
		var is_inside = MathF.Abs( box.Center.x ) < box.Size.x / 4 && MathF.Abs( box.Center.y ) < box.Size.y / 4;
		return (is_inside ? Vector3.Zero : box.Center).WithZ( box.Mins.z );
	}

	private static void GrowTree( Random random, BBox box, List<SimpleVertex> wood, List<SimpleVertex> leaves )
	{
		var crown = new BBox( box.Mins + Vector3.Up * box.Size.z * CROWN_START, box.Maxs );
		GrowLimbs( random, box, crown, wood );
		AddCrown( random, crown, CROWN_CLUSTERS, leaves );
	}

	// adds a trunk with branches that reach into a crown, each with smaller ones of its own
	private static void GrowLimbs( Random random, BBox box, BBox crown, List<SimpleVertex> wood )
	{
		var foot = GetFoot( box );
		var width = GetTrunkWidth( box );
		var top = Vector3.Lerp( crown.Center, foot.WithZ( crown.Maxs.z ), 0.5f );
		AddLimb( wood, foot, top, width );

		for ( var i = 0; i < BRANCHES; i++ )
		{
			var along = 0.4f + 0.55f * i / BRANCHES;
			var start = Vector3.Lerp( foot, top, along );
			var angle = i * 2.4f + Between( random, -0.3f, 0.3f );
			var end = crown.Center + new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), Between( random, -0.2f, 0.9f ) ) * crown.Size * Between( random, 0.3f, 0.42f );
			var thick = width * BRANCH_WIDTH * (1.3f - along);
			AddLimb( wood, start, end, thick );

			for ( var twig = 0; twig < 3; twig++ )
			{
				var from = Vector3.Lerp( start, end, 0.4f + twig * 0.2f );
				AddLimb( wood, from, from + (end - start) * 0.3f + GetDirection( random ) * crown.Size * 0.12f, thick * 0.5f );
			}
		}
	}

	// adds rings of drooping branches that get shorter towards the top
	private static void GrowPine( Random random, BBox box, List<SimpleVertex> wood, List<SimpleVertex> leaves )
	{
		var foot = GetFoot( box );
		var top = foot.WithZ( box.Maxs.z );
		AddLimb( wood, foot, top, GetTrunkWidth( box ) );

		for ( var layer = 0; layer < PINE_LAYERS; layer++ )
		{
			var height = PINE_START + (1 - PINE_START) * layer / PINE_LAYERS;
			var start = Vector3.Lerp( foot, top, height );

			for ( var i = 0; i < PINE_BRANCHES; i++ )
			{
				var angle = (i + layer * 0.37f) * MathF.Tau / PINE_BRANCHES + Between( random, -0.2f, 0.2f );
				var out_of = new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0 );
				var length = (box.Size.x + box.Size.y) / 4 * (1.06f - height) * Between( random, 0.85f, 1.1f );
				var along = (out_of - Vector3.Up * PINE_DROOP) * length;
				var across = Vector3.Cross( Vector3.Up, out_of ) * length * 0.45f;
				AddCard( leaves, start + along / 2, along / 2, across, _ => (out_of + Vector3.Up).Normal );
			}
		}

		var tip = Vector3.Up * box.Size.z * 0.08f;

		foreach ( var side in new[] { Vector3.Forward, Vector3.Left } )
		{
			AddCard( leaves, top - tip, tip, side * tip.z * 0.6f, _ => Vector3.Up );
		}
	}

	// adds clusters of leaves around the inside of a round crown, lit as if it were one soft shape
	private static void AddCrown( Random random, BBox crown, int count, List<SimpleVertex> leaves )
	{
		var size = (crown.Size.x + crown.Size.y + crown.Size.z) / 6 * MathF.Min( 0.6f, 4.5f / MathF.Sqrt( count ) );
		var room = Vector3.Max( crown.Size / 2 - size * 0.7f, 0 );

		for ( var i = 0; i < count; i++ )
		{
			var middle = crown.Center + GetDirection( random ) * room * Between( random, 0.55f, 1f );
			AddCluster( random, leaves, middle, size * Between( random, 0.8f, 1.2f ), GetDirection( random ), corner => (corner - crown.Center).Normal );
		}
	}

	// adds clusters of leaves all over the sides and the top of a box
	private static void AddHedge( Random random, BBox box, List<SimpleVertex> leaves )
	{
		var area = 2 * (box.Size.x + box.Size.y) * box.Size.z + box.Size.x * box.Size.y;
		var step = MathF.Max( HEDGE_STEP, MathF.Sqrt( area / HEDGE_CLUSTERS ) );
		var size = step * HEDGE_CLUSTER / 2;

		foreach ( var side in new[] { Vector3.Forward, Vector3.Backward, Vector3.Left, Vector3.Right, Vector3.Up } )
		{
			var (across, up) = side.z > 0 ? (Vector3.Forward, Vector3.Left) : (Vector3.Cross( Vector3.Up, side ), Vector3.Up);
			var (wide, high) = (MathF.Abs( across.Dot( box.Size ) ), MathF.Abs( up.Dot( box.Size ) ));
			var middle = box.Center + side * (MathF.Abs( side.Dot( box.Size ) ) / 2 - size * 0.3f);

			for ( var x = step / 2; x < wide; x += step )
			{
				for ( var y = step / 2; y < high; y += step )
				{
					var place = middle + across * (x - wide / 2 + Between( random, -4, 4 )) + up * (y - high / 2 + Between( random, -4, 4 ));
					AddCluster( random, leaves, place, size, (side + GetDirection( random ) * HEDGE_LEAN).Normal, corner => (side + (corner - place) / size * 0.4f).Normal );
				}
			}
		}
	}

	// adds a square picture of leaves that faces a direction
	private static void AddCluster( Random random, List<SimpleVertex> leaves, Vector3 middle, float size, Vector3 facing, Func<Vector3, Vector3> get_normal )
	{
		var right = Vector3.Cross( facing, GetDirection( random ) ).Normal;
		AddCard( leaves, middle, right * size, Vector3.Cross( facing, right ) * size, get_normal );
	}

	// adds a flat picture whose left to right and bottom to top go along two directions from its middle
	private static void AddCard( List<SimpleVertex> leaves, Vector3 middle, Vector3 right, Vector3 up, Func<Vector3, Vector3> get_normal )
	{
		SimpleVertex Corner( int x, int y )
		{
			var place = middle + right * x + up * y;
			return new SimpleVertex( place, get_normal( place ), right.Normal, new Vector2( (x + 1) / 2f, (1 - y) / 2f ) );
		}

		var (a, b, c, d) = (Corner( -1, -1 ), Corner( 1, -1 ), Corner( 1, 1 ), Corner( -1, 1 ));
		leaves.AddRange( [a, b, c, a, c, d] );
	}

	// adds a round piece of wood that gets thinner towards its end
	private static void AddLimb( List<SimpleVertex> wood, Vector3 from, Vector3 to, float width )
	{
		var along = to - from;
		var side = Vector3.Cross( along, MathF.Abs( along.Normal.z ) > 0.9f ? Vector3.Forward : Vector3.Up ).Normal;
		var other = Vector3.Cross( along.Normal, side );
		var around = MathF.Max( 1, MathF.Round( width * MathF.Tau / BARK_SIZE ) );

		SimpleVertex Corner( int i, bool is_end )
		{
			var angle = i * MathF.Tau / LIMB_SIDES;
			var out_of = side * MathF.Cos( angle ) + other * MathF.Sin( angle );
			var place = (is_end ? to : from) + out_of * width * (is_end ? TAPER : 1);
			var tangent = other * MathF.Cos( angle ) - side * MathF.Sin( angle );
			return new SimpleVertex( place, out_of, tangent, new Vector2( around * i / LIMB_SIDES, is_end ? -along.Length / BARK_SIZE : 0 ) );
		}

		for ( var i = 0; i < LIMB_SIDES; i++ )
		{
			var (a, b, c, d) = (Corner( i, false ), Corner( i + 1, false ), Corner( i + 1, true ), Corner( i, true ));
			wood.AddRange( [a, b, c, a, c, d] );
		}
	}

	private static Mesh MakeMesh( Material material, List<SimpleVertex> vertices )
	{
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( vertices.Count, Enumerable.Range( 0, vertices.Count ).ToList() );
		mesh.Bounds = BBox.FromPoints( vertices.Select( vertex => vertex.position ) );
		return mesh;
	}

	private static float Between( Random random, float low, float high )
	{
		return low + random.NextSingle() * (high - low);
	}

	private static Vector3 GetDirection( Random random )
	{
		var height = Between( random, -1, 1 );
		var angle = Between( random, 0, MathF.Tau );
		var wide = MathF.Sqrt( 1 - height * height );
		return new Vector3( MathF.Cos( angle ) * wide, MathF.Sin( angle ) * wide, height );
	}
}
