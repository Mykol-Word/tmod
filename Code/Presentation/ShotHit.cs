// what a straight line through the world meets first
public readonly record struct ShotHit( TraceHit Trace, Vector3 Position, GameObject Target )
{
	private const int SKY_FLAGS = 0x2 | 0x4;

	// true if there is something, which the sky is not
	public bool IsHit => Trace.IsHit && (Trace.SurfaceFlags & SKY_FLAGS) == 0;
	public Vector3 Normal => Trace.Normal;
	public Surface Surface => Surface.FindByName( GroundKind.Find( Trace.Surface ).SurfaceName );
}
