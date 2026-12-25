// poses a body the way the server's physics lays it down
public sealed class RagdollView
{
	private const int MAX_PARTS = 32;

	private static readonly string[] POSITIONS = Enumerable.Range( 0, MAX_PARTS ).Select( i => $"m_ragPos[ {i} ]" ).ToArray();
	private static readonly string[] ANGLES = Enumerable.Range( 0, MAX_PARTS ).Select( i => $"m_ragAngles[ {i} ]" ).ToArray();

	private readonly List<EntityMotion> parts = new();

	// returns true if an entity is one whose parts the server moves
	public static bool Fits( Entity entity )
	{
		return entity.Class.FindSlot( POSITIONS[0] ) >= 0;
	}

	// takes in where the parts are in the latest snapshot
	public void AddSnapshot( double time, Entity entity )
	{
		for ( var i = 0; i < MAX_PARTS; i++ )
		{
			if ( parts.Count == i )
				parts.Add( new EntityMotion() );

			var angles = entity.GetVector( ANGLES[i] );
			parts[i].Add( time, entity.GetVector( POSITIONS[i] ), Rotation.From( angles.X, angles.Y, angles.Z ) );
		}
	}

	// lays a model down the way its parts were at a point in server time
	public void Pose( BonePose pose, IReadOnlyList<MdlSolid> solids, Transform body, double time )
	{
		var places = new Dictionary<int, Transform>();

		for ( var i = 0; i < solids.Count && i < parts.Count; i++ )
		{
			places[solids[i].Bone] = body.ToLocal( parts[i].Get( time ) );
		}

		pose.Rest( places );
	}
}
