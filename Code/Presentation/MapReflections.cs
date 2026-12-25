using Vector = System.Numerics.Vector3;

// takes pictures of a map at the places it was made to have them, for shiny surfaces to mirror
public sealed class MapReflections : Component
{
	private const int MOST = 64;
	private const int BEHIND = 0;
	private const float WALL = 8;
	private const float FURTHEST = 16384;

	// how long props get to appear before the pictures are taken again
	private const float SETTLE_TIME = 8;

	private readonly List<EnvmapProbe> probes = new();
	private EnvmapProbe replaced;
	private bool is_settled;
	private TimeSince shown;

	// adds pictures to a map, each for the room around it and the largest also for everywhere else
	public static void Add( GameObject target, IEnumerable<Vector> places, MapLighting lighting )
	{
		var rooms = places.Take( MOST ).Select( place => (Place: place, Room: GetRoom( lighting, place )) ).OrderByDescending( room => room.Room.Volume ).ToList();

		if ( rooms.Count == 0 )
			return;

		var view = target.AddComponent<MapReflections>();
		view.AddProbe( rooms[0].Place, new BBox( lighting.Grids[0].Low, lighting.Grids[0].High ), BEHIND );

		for ( var i = 0; i < rooms.Count; i++ )
		{
			view.AddProbe( rooms[i].Place, rooms[i].Room, i + 1 );
		}
	}

	protected override void OnEnabled()
	{
		shown = 0;
		replaced = Scene.GetAllComponents<EnvmapProbe>().FirstOrDefault( probe => probe.Mode == EnvmapProbe.EnvmapProbeMode.CustomTexture );

		if ( replaced is not null )
			replaced.Enabled = false;
	}

	protected override void OnDisabled()
	{
		if ( replaced.IsValid() )
			replaced.Enabled = true;
	}

	protected override void OnUpdate()
	{
		if ( is_settled || shown < SETTLE_TIME )
			return;

		is_settled = true;

		foreach ( var probe in probes )
		{
			probe.Dirty = true;
		}
	}

	private void AddProbe( Vector place, BBox room, int priority )
	{
		var probe = new GameObject( GameObject, true, "reflections" ).AddComponent<EnvmapProbe>( false );
		probe.WorldPosition = place;
		probe.Bounds = room.Translate( -(Vector3)place );
		probe.Mode = EnvmapProbe.EnvmapProbeMode.Realtime;
		probe.UpdateStrategy = EnvmapProbe.CubemapDynamicUpdate.OnEnabled;
		probe.ZNear = 1;
		probe.ZFar = FURTHEST;
		probe.Feathering = WALL;
		probe.Priority = priority;
		probe.Enabled = true;
		probes.Add( probe );
	}

	// returns the box up to the walls around a place, and a little into them
	private static BBox GetRoom( MapLighting lighting, Vector place )
	{
		var (low, high) = lighting.FindWalls( place );
		return new BBox( low, high ).Grow( WALL );
	}
}
