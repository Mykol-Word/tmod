using System;

// pieces of glass or tiles that fly off a window or wall and fall
public static class Shards
{
	private const string TILE = "materials/default/white.vmat";
	private const string GLASS = "materials/sbox/glass/glass_a.vmat";
	private const int SHAPES = 5;
	private const int MOST = 400;
	private const float THICKNESS = 0.08f;
	private const float SPREAD = 25;
	private const float PUSH = 40;
	private const float MOST_SPEED = 600;
	private const float MOST_SPIN = 400;
	private const float SECONDS = 3;
	private const float GRAVITY = 800;

	private static readonly Dictionary<bool, List<Model>> shapes = new();

	// throws the pieces of a wall that starts at a corner, pushed away from a place
	public static GameObject Show( Transform corner, Vector2 size, float piece, Vector3 force, Vector3 force_place, bool is_glass, Color colour )
	{
		var holder = new GameObject( true, "shards" );
		var effect = holder.GetOrAddComponent<ParticleEffect>();
		var renderer = holder.AddComponent<ParticleModelRenderer>();
		renderer.Choices = GetShapes( is_glass ).Select( shape => new ParticleModelRenderer.ModelEntry { Model = shape } ).ToList();
		renderer.CastShadows = false;

		effect.MaxParticles = MOST;
		effect.Lifetime = SECONDS;
		effect.ApplyColor = true;
		effect.Tint = colour;
		effect.Force = true;
		effect.ForceDirection = Vector3.Down * GRAVITY;
		effect.Collision = true;
		effect.Bounce = 0.2f;
		effect.Friction = 0.6f;

		// larger pieces rather than more than can be shown
		piece = MathF.Max( piece, MathF.Sqrt( size.x * size.y / MOST ) );
		var (wide, high) = ((int)(size.x / piece), (int)(size.y / piece));

		for ( var i = 0; i < wide * high; i++ )
		{
			var place = corner.Position + corner.Rotation.Right * ((i % wide + 0.5f) * piece) + corner.Rotation.Up * ((i / wide + 0.5f) * piece);
			var shard = effect.Emit( place, 0 );
			var push = Game.Random.Int( 3 ) == 0 ? Vector3.Zero : force * (PUSH / MathF.Max( place.DistanceSquared( force_place ), 1 ));
			shard.Velocity = push.ClampLength( MOST_SPEED ) + Vector3.Random * SPREAD;
			shard.Size = piece * Game.Random.Float( 0.5f, 1.5f );
			shard.Angles = corner.Rotation.Angles();
		}

		// a shard turns until it lands
		effect.OnStep = ( shard, delta ) =>
		{
			if ( shard.HitTime <= 0 )
				shard.Angles += new Angles( shard.Rand( 1 ) - 0.5f, shard.Rand( 2 ) - 0.5f, shard.Rand( 3 ) - 0.5f ) * (2 * MOST_SPIN * delta);
		};

		holder.AddComponent<Fading>().Seconds = SECONDS;
		return holder;
	}

	// returns thin uneven triangles and quads of one unit, standing up like a wall
	private static List<Model> GetShapes( bool is_glass )
	{
		if ( !shapes.TryGetValue( is_glass, out var found ) )
			shapes[is_glass] = found = Enumerable.Range( 0, SHAPES ).Select( i => MakeShape( new Random( i ), Material.Load( is_glass ? GLASS : TILE ) ) ).ToList();

		return found;
	}

	private static Model MakeShape( Random random, Material material )
	{
		var count = random.Next( 3, 5 );
		var corners = Enumerable.Range( 0, count ).Select( i => (i + 0.7f * random.NextSingle()) * MathF.Tau / count ).Select( turn => new Vector3( 0, MathF.Cos( turn ), MathF.Sin( turn ) ) / 2 ).ToList();
		var vertices = new List<Vertex>();

		foreach ( var side in new[] { 1, -1 } )
		{
			for ( var i = 2; i < count; i++ )
			{
				foreach ( var corner in side == 1 ? new[] { 0, i - 1, i } : [0, i, i - 1] )
				{
					vertices.Add( new Vertex( corners[corner] + Vector3.Forward * (side * THICKNESS / 2), Vector3.Forward * side, new Vector4( Vector3.Left, 1 ), new Vector2( corners[corner].y, corners[corner].z ) ) );
				}
			}
		}

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( vertices.Count, Enumerable.Range( 0, vertices.Count ).ToList() );
		mesh.Bounds = BBox.FromPositionAndSize( Vector3.Zero, 1 );
		return Model.Builder.WithName( "shard" ).AddMesh( mesh ).Create();
	}
}
