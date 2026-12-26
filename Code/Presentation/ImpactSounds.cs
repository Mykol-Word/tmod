// plays what is heard when bullets hit something, which gmod leaves to each client
public sealed class ImpactSounds
{
	private const uint MASK_SHOT = 0x4600400B;
	private const float PAST = 8;

	// how near to another of the same shot a hit is not heard by itself
	private const float GROUP = 300;

	private readonly WorldView world;
	private readonly List<Vector3> heard = new();

	public ImpactSounds( WorldView world )
	{
		this.world = world;
	}

	// makes the next hits part of a new shot
	public void BeginShot()
	{
		heard.Clear();
	}

	// plays a hit at the end of a line, unless one near it was already heard
	public void Play( Vector3 start, Vector3 end, Entity shooter )
	{
		if ( heard.Any( place => place.DistanceSquared( end ) < GROUP * GROUP ) )
			return;

		var past = end + (end - start).Normal * PAST;
		var hit = world.Lua.World.Trace( new TraceQuery( start, past, default, default, MASK_SHOT, false, entity => entity != shooter ) );

		if ( hit.IsHit )
			Play( world.Lua.Surfaces.Find( hit.Surface ), end );
	}

	// plays a hit on something at a place
	public void Play( SurfaceKind surface, Vector3 place )
	{
		if ( surface is not { Bullet.Length: > 0 } )
			return;

		heard.Add( place );
		world.Lua.Sounds.Play( new SoundRequest( surface.Bullet ) { Position = place } );
	}
}
