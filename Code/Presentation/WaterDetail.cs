using Vector = System.Numerics.Vector3;

// shows water only where it could be in sight, and as a clear mirror only near, as far as the map's author wants, since each such pool draws the world again
public sealed class WaterDetail : Component
{
	// how far apart the places are where water is checked for being in sight, and how high above it
	private const float SPACING = 128;
	private const int MOST_PLACES = 16;
	private const float HEIGHT = 4;

	// how many seconds water stays as it is after it was last in sight, so it does not change back and forth
	private const float LINGERING = 2;

	private readonly List<Pool> pools = new();
	private int eye_part = -1;
	private bool[] seen;

	public BspCollision Collision { get; set; }
	public BspVisibility Visibility { get; set; }

	// how far away water is still clear
	public float Reach { get; set; }

	public Material Clear { get; set; }
	public Material Plain { get; set; }

	// starts choosing how a pool looks
	public void Add( WaterBody body, ConvexShape shape )
	{
		pools.Add( new Pool( body, shape.Low, shape.High, FindParts( shape.Low, shape.High ) ) );
	}

	protected override void OnUpdate()
	{
		Vector eyes = Scene.Camera.WorldPosition;
		var part = Collision.GetPart( eyes );

		if ( part != eye_part )
		{
			eye_part = part;
			seen = Visibility.GetSeen( part );
		}

		foreach ( var pool in pools )
		{
			var distance = Vector.Distance( eyes, Vector.Clamp( eyes, pool.Low, pool.High ) );

			if ( distance == 0 || IsSeen( pool ) )
			{
				pool.ShownUntil = Time.Now + LINGERING;

				if ( distance < Reach )
					pool.ClearUntil = pool.ShownUntil;
			}

			pool.Body.Enabled = Time.Now < pool.ShownUntil;

			var is_clear = Time.Now < pool.ClearUntil;
			pool.Body.Reflections = is_clear ? WaterBody.ReflectionType.Planar : WaterBody.ReflectionType.ScreenSpace;
			pool.Body.Material = is_clear ? Clear : Plain;
		}
	}

	private bool IsSeen( Pool pool )
	{
		return seen is null || pool.Parts.Count == 0 || pool.Parts.Any( part => part < seen.Length && seen[part] );
	}

	// returns the parts of the map that are right above some water
	private HashSet<int> FindParts( Vector low, Vector high )
	{
		var across = ((int)((high.X - low.X) / SPACING) + 1).Clamp( 1, MOST_PLACES );
		var along = ((int)((high.Y - low.Y) / SPACING) + 1).Clamp( 1, MOST_PLACES );
		var parts = new HashSet<int>();

		for ( var i = 0; i < across * along; i++ )
		{
			var x = MathX.Lerp( low.X, high.X, (i % across + 0.5f) / across );
			var y = MathX.Lerp( low.Y, high.Y, (i / across + 0.5f) / along );
			parts.Add( Collision.GetPart( new Vector( x, y, high.Z + HEIGHT ) ) );
		}

		parts.Remove( -1 );
		return parts;
	}

	private sealed record Pool( WaterBody Body, Vector Low, Vector High, HashSet<int> Parts )
	{
		public float ShownUntil { get; set; }
		public float ClearUntil { get; set; }
	}
}
