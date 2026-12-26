using System;

// makes simple solids of any size, for the plates, tubes and blocks people build with and for things nothing resembles
public static class StandInShapes
{
	public const string BOX = "box";
	public const string BALL = "sphere";
	public const string FRAME = "frame";

	private const int SIDES = 24;
	private const float TILE = 128f;
	private const float SMALLEST_SIDE = 1f;
	private const float TUBE_HOLE = 0.88f;
	private const float FRAME_WIDTH = 0.06f;
	private const float SMOOTH = 0.7f;

	// how thick a post and its arms are at most, and how far below its top those are
	private const float POST_RADIUS = 5f;
	private const float ARM_DEPTH = 0.03f;
	private const string TYRE = "materials/sbox/trimsheets/rubber/rubber_trim_01.vmat";

	private static readonly Color CAR_COLOUR = new( 0.35f, 0.4f, 0.42f );

	// outlines from -1 to 1, as distance from the middle and height, turned around to make round shapes
	private static readonly Vector2[] CYLINDER = { new( 0, -1 ), new( 1, -1 ), new( 1, 1 ), new( 0, 1 ) };
	private static readonly Vector2[] CONE = { new( 0, -1 ), new( 1, -1 ), new( 0, 1 ) };
	private static readonly Vector2[] TUBE = { new( TUBE_HOLE, -1 ), new( 1, -1 ), new( 1, 1 ), new( TUBE_HOLE, 1 ), new( TUBE_HOLE, -1 ) };
	private static readonly Vector2[] ROUND = Enumerable.Range( 0, 13 ).Select( i => new Vector2( MathF.Sin( i * MathF.PI / 12 ), -MathF.Cos( i * MathF.PI / 12 ) ) ).ToArray();
	private static readonly Vector2[] ROCK = { new( 0, -1 ), new( 0.9f, -1 ), new( 1, -0.4f ), new( 0.8f, 0.3f ), new( 0.45f, 0.85f ), new( 0, 1 ) };

	private static readonly Dictionary<(string, BBox, Material), Model> models = new();

	// returns a shape by its name in the table of stand-ins, filling a box
	public static Model Get( string shape, BBox box, Material material )
	{
		box = new BBox( box.Mins, Vector3.Max( box.Maxs, box.Mins + SMALLEST_SIDE ) );
		var key = (shape, box, material);

		if ( !models.TryGetValue( key, out var model ) )
			models[key] = model = StandInPlants.Build( shape, box ) ?? Build( shape, box, material );

		return model;
	}

	private static Model Build( string shape, BBox box, Material material )
	{
		var parts = new List<(Material, List<Vector3>)>();

		switch ( shape )
		{
			case "cylinder":
				parts.Add( (material, Turn( CYLINDER, box )) );
				break;
			case "cone":
				parts.Add( (material, Turn( CONE, box )) );
				break;
			case "tube":
				parts.Add( (material, Turn( TUBE, box )) );
				break;
			case BALL:
				parts.Add( (material, Turn( ROUND, box )) );
				break;
			case "rock":
				parts.Add( (material, Turn( ROCK, box, 9 )) );
				break;
			case "wedge":
				parts.Add( (material, MakeWedge( box )) );
				break;
			case FRAME:
				parts.Add( (material, MakeFrame( box )) );
				break;
			case "post":
				parts.Add( (material, MakePost( box )) );
				break;
			case "car":
				AddCar( parts, box );
				break;
			default:
				parts.Add( (material, MakeBox( box.Mins, box.Maxs )) );
				break;
		}

		return Build( shape, parts );
	}

	// returns the triangles of a ball or box
	public static List<Vector3> GetCorners( string shape, BBox box )
	{
		return shape == BALL ? Turn( ROUND, box ) : MakeBox( box.Mins, box.Maxs );
	}

	// returns a model of parts that are given as triangles
	public static Model Build( string name, List<(Material, List<Vector3>)> parts )
	{
		var builder = Model.Builder.WithName( $"stand-in {name}" );

		foreach ( var (look, corners) in parts )
		{
			builder.AddMesh( MakeMesh( look, corners ) );
			builder.AddCollisionMesh( corners, Enumerable.Range( 0, corners.Count ).ToList() );
		}

		return builder.Create();
	}

	// returns the triangles made by turning an outline around the box's roundest axis
	private static List<Vector3> Turn( Vector2[] outline, BBox box, int sides = SIDES )
	{
		var size = box.Size;
		var axis = 2;

		if ( Difference( size.y, size.z ) < Difference( size.x, size.y ) )
			axis = 0;

		if ( Difference( size.x, size.z ) < MathF.Min( Difference( size.x, size.y ), Difference( size.y, size.z ) ) )
			axis = 1;

		Vector3 Corner( Vector2 point, int side )
		{
			var angle = side * MathF.Tau / sides;
			var (a, b) = (point.x * MathF.Cos( angle ), point.x * MathF.Sin( angle ));
			var place = axis switch { 0 => new Vector3( point.y, a, b ), 1 => new Vector3( b, point.y, a ), _ => new Vector3( a, b, point.y ) };
			return box.Center + place * size / 2;
		}

		var corners = new List<Vector3>();

		for ( var i = 0; i < outline.Length - 1; i++ )
		{
			for ( var side = 0; side < sides; side++ )
			{
				AddFace( corners, Corner( outline[i], side ), Corner( outline[i], side + 1 ), Corner( outline[i + 1], side + 1 ), Corner( outline[i + 1], side ) );
			}
		}

		return corners;
	}

	private static float Difference( float a, float b )
	{
		return MathF.Abs( MathF.Log( a / b ) );
	}

	private static List<Vector3> MakeBox( Vector3 low, Vector3 high )
	{
		return MakePrism( [new( low.x, low.y, low.z ), new( high.x, low.y, low.z ), new( high.x, high.y, low.z ), new( low.x, high.y, low.z )], Vector3.Up * (high.z - low.z) );
	}

	// returns half a box, cut from corner to corner, or to a point in the middle if the model hangs evenly around its origin
	private static List<Vector3> MakeWedge( BBox box )
	{
		var size = box.Size;
		var thin = size.x < size.y && size.x < size.z ? 0 : size.y < size.z ? 1 : 2;
		var (a, b) = thin switch { 0 => (1, 2), 1 => (2, 0), _ => (0, 1) };

		// the origin of a triangle is nearer its square corner than its tips
		Vector3 Corner( bool far_a, bool far_b )
		{
			var place = box.Mins;
			place[a] = (box.Center[a] < 0) != far_a ? box.Maxs[a] : box.Mins[a];
			place[b] = (box.Center[b] < 0) != far_b ? box.Maxs[b] : box.Mins[b];
			return place;
		}

		var (square, tip, other) = (Corner( false, false ), Corner( true, false ), Corner( false, true ));

		if ( MathF.Abs( box.Center[b] ) < size[b] * 0.05f && MathF.Abs( box.Center[a] ) > size[a] * 0.05f )
			tip[b] = box.Center[b];

		var depth = Vector3.Zero;
		depth[thin] = size[thin];
		return MakePrism( Vector3.Dot( Vector3.Cross( tip - square, other - square ), depth ) > 0 ? [square, tip, other] : [square, other, tip], depth );
	}

	// returns the twelve edges of a box as beams
	private static List<Vector3> MakeFrame( BBox box )
	{
		var width = MathF.Max( SMALLEST_SIDE, MathF.Min( box.Size.x, MathF.Min( box.Size.y, box.Size.z ) ) * FRAME_WIDTH );
		var corners = new List<Vector3>();

		for ( var axis = 0; axis < 3; axis++ )
		{
			for ( var i = 0; i < 4; i++ )
			{
				var (low, high) = (box.Mins, box.Maxs);
				var (a, b) = ((axis + 1) % 3, (axis + 2) % 3);
				low[a] = i % 2 == 0 ? box.Mins[a] : box.Maxs[a] - width;
				low[b] = i / 2 == 0 ? box.Mins[b] : box.Maxs[b] - width;
				high[a] = low[a] + width;
				high[b] = low[b] + width;
				corners.AddRange( MakeBox( low, high ) );
			}
		}

		return corners;
	}

	// returns a pole that stands on the model's origin, with arms near its top that reach as far as the box does
	private static List<Vector3> MakePost( BBox box )
	{
		var foot = Vector3.Zero.Clamp( box.Mins, box.Maxs );
		var radius = MathF.Min( POST_RADIUS, MathF.Min( box.Size.x, box.Size.y ) / 2 );
		var corners = Turn( CYLINDER, new BBox( new Vector3( foot.x - radius, foot.y - radius, box.Mins.z ), new Vector3( foot.x + radius, foot.y + radius, box.Maxs.z ) ) );
		var (low, high) = (box.Maxs.z - box.Size.z * ARM_DEPTH * 2, box.Maxs.z - box.Size.z * ARM_DEPTH);

		if ( box.Size.x > box.Size.y )
			corners.AddRange( MakeBox( new Vector3( box.Mins.x, foot.y - radius, low ), new Vector3( box.Maxs.x, foot.y + radius, high ) ) );
		else
			corners.AddRange( MakeBox( new Vector3( foot.x - radius, box.Mins.y, low ), new Vector3( foot.x + radius, box.Maxs.y, high ) ) );

		return corners;
	}

	// adds a body, a cabin with windows and four wheels
	private static void AddCar( List<(Material, List<Vector3>)> parts, BBox box )
	{
		var is_sideways = box.Size.y > box.Size.x;

		BBox Along( float back, float left, float bottom, float front, float right, float top )
		{
			return is_sideways ? Part( box, left, back, bottom, right, front, top ) : Part( box, back, left, bottom, front, right, top );
		}

		var body = Along( 0, 0, 0.15f, 1, 1, 0.6f );
		var cabin = Along( 0.22f, 0.08f, 0.6f, 0.72f, 0.92f, 0.96f );
		var roof = Along( 0.24f, 0.06f, 0.96f, 0.7f, 0.94f, 1 );
		parts.Add( (StandInMaterials.Plain( CAR_COLOUR ), [.. MakeBox( body.Mins, body.Maxs ), .. MakeBox( roof.Mins, roof.Maxs )]) );
		parts.Add( (StandInMaterials.For( "glass" ), MakeBox( cabin.Mins, cabin.Maxs )) );

		foreach ( var (along, across) in new[] { (0.12f, 0f), (0.12f, 0.85f), (0.7f, 0f), (0.7f, 0.85f) } )
		{
			var wheel = Along( along, across, 0, along + 0.17f, across + 0.15f, 0.42f );
			parts.Add( (Material.Load( TYRE ), Turn( CYLINDER, wheel )) );
		}
	}

	// returns the piece of a box between two places given from 0 to 1
	private static BBox Part( BBox box, float x, float y, float z, float to_x, float to_y, float to_z )
	{
		return new BBox( box.Mins + box.Size * new Vector3( x, y, z ), box.Mins + box.Size * new Vector3( to_x, to_y, to_z ) );
	}

	// returns a flat shape, given anticlockwise as seen from where it is pulled to, with thickness
	private static List<Vector3> MakePrism( Vector3[] shape, Vector3 depth )
	{
		var corners = new List<Vector3>();

		for ( var i = 0; i < shape.Length; i++ )
		{
			var next = shape[(i + 1) % shape.Length];
			AddFace( corners, shape[i], next, next + depth, shape[i] + depth );
		}

		for ( var i = 2; i < shape.Length; i++ )
		{
			corners.AddRange( [shape[0] + depth, shape[i - 1] + depth, shape[i] + depth] );
			corners.AddRange( [shape[0], shape[i], shape[i - 1]] );
		}

		return corners;
	}

	// adds two triangles, leaving out those that are only a line
	private static void AddFace( List<Vector3> corners, Vector3 a, Vector3 b, Vector3 c, Vector3 d )
	{
		if ( !a.AlmostEqual( b ) )
			corners.AddRange( [a, b, c] );

		if ( !c.AlmostEqual( d ) )
			corners.AddRange( [a, c, d] );
	}

	// returns a mesh with textures laid over it at their real size, and soft edges where faces nearly line up, held by the bones given for its corners if any
	public static Mesh MakeMesh( Material material, List<Vector3> corners, List<int> bones = null )
	{
		var normals = Enumerable.Range( 0, corners.Count / 3 ).Select( i => Vector3.Cross( corners[i * 3 + 1] - corners[i * 3], corners[i * 3 + 2] - corners[i * 3] ).Normal ).ToList();
		var around = Enumerable.Range( 0, corners.Count ).ToLookup( i => corners[i].SnapToGrid( 0.01f ), i => normals[i / 3] );
		var vertices = corners.Select( ( corner, i ) => MakeVertex( corner, normals[i / 3], around[corner.SnapToGrid( 0.01f )] ) ).ToList();

		var mesh = new Mesh( material );

		if ( bones is null )
			mesh.CreateVertexBuffer( vertices.Count, vertices );
		else
			mesh.CreateVertexBuffer( vertices.Count, vertices.Zip( bones, ( vertex, bone ) => new SkinVertex( vertex, bone ) ).ToList() );

		mesh.CreateIndexBuffer( vertices.Count, Enumerable.Range( 0, vertices.Count ).ToList() );
		mesh.Bounds = BBox.FromPoints( corners );
		return mesh;
	}

	private static SimpleVertex MakeVertex( Vector3 corner, Vector3 face, IEnumerable<Vector3> neighbours )
	{
		var normal = neighbours.Where( other => other.Dot( face ) > SMOOTH ).Aggregate( Vector3.Zero, ( sum, other ) => sum + other ).Normal;
		var tangent = MathF.Abs( face.z ) > SMOOTH ? Vector3.Forward : Vector3.Cross( Vector3.Up, face ).Normal;
		var down = Vector3.Cross( face, tangent );
		return new SimpleVertex( corner, normal, tangent, new Vector2( corner.Dot( tangent ), corner.Dot( down ) ) / TILE );
	}
}
