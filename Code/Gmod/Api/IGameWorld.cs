using Vector = System.Numerics.Vector3;

// how the world is seen, with angles as pitch, yaw and roll
public readonly record struct Viewpoint( Vector Position, Vector Angles, float FieldOfView, bool ShowsPlayer );

// what a trace asks: a path, how large what moves along it is, and what it stops at
public readonly record struct TraceQuery( Vector Start, Vector End, Vector Mins, Vector Maxs, uint Mask, bool IgnoresWorld, System.Func<Entity, bool> Filter );

// where a trace stopped, with no entity if that was the map
public readonly record struct TraceHit( float Fraction, Vector Normal, bool IsHit, bool StartsSolid, Entity Entity, string Texture = "", uint Contents = 0, int SurfaceFlags = 0, int Material = 0 );

// what is known of a model without looking at an entity that has it
public interface IModelInfo
{
	Vector Mins { get; }
	Vector Maxs { get; }
	int SkinCount { get; }
	IReadOnlyList<string> Bones { get; }
	IReadOnlyList<string> Attachments { get; }
	IReadOnlyDictionary<int, string> Sequences { get; }
	IReadOnlyList<(string Name, int Count)> BodyGroups { get; }
}

// what the game shows and hides from lua behind: the world as it looks right now
public interface IGameWorld
{
	// where the player looks from, with the horizontal field of view in degrees
	(Vector Position, Vector Angles, float FieldOfView) Eyes { get; }

	// true while the player's own body is drawn
	bool IsPlayerShown { get; }
	bool HidesViewModel { get; set; }

	(Vector Position, Vector Angles) GetPlace( Entity entity );
	Vector GetVelocity( Entity entity );
	(Vector Position, Vector Angles)? GetBone( Entity entity, string bone );
	(Vector Position, Vector Angles)? GetAttachment( Entity entity, string attachment );
	TraceHit Trace( in TraceQuery query );

	// returns what is in the way of light and movement at a point, as gmod's contents flags
	uint GetContents( Vector point );

	// returns a model, or null if neither the server nor the game has it
	IModelInfo FindModel( string path );
	void PlaySound( string name, Vector? position, Entity source, float level, float pitch, float volume, int channel );
	void StopSound( string name, Entity source );
	double GetSoundLength( string name );
}

// a world that is only what the server says, for running lua without showing anything
public sealed class BareWorld : IGameWorld
{
	private readonly GameClient client;

	public BareWorld( GameClient client )
	{
		this.client = client;
	}

	public (Vector Position, Vector Angles, float FieldOfView) Eyes => (client.Player?.GetVector( "m_vecOrigin" ) ?? default, new Vector( client.Commands.Input.Pitch, client.Commands.Input.Yaw, 0 ), 75);

	public bool IsPlayerShown => false;
	public bool HidesViewModel { get; set; }

	public (Vector Position, Vector Angles) GetPlace( Entity entity )
	{
		return (entity.GetVector( "m_vecOrigin" ), entity.GetVector( "m_angRotation" ));
	}

	public Vector GetVelocity( Entity entity )
	{
		return new Vector( entity.GetFloat( "m_vecVelocity[0]" ), entity.GetFloat( "m_vecVelocity[1]" ), entity.GetFloat( "m_vecVelocity[2]" ) );
	}

	public (Vector Position, Vector Angles)? GetBone( Entity entity, string bone )
	{
		return null;
	}

	public (Vector Position, Vector Angles)? GetAttachment( Entity entity, string attachment )
	{
		return null;
	}

	public TraceHit Trace( in TraceQuery query )
	{
		return new TraceHit( 1, default, false, false, null );
	}

	public uint GetContents( Vector point )
	{
		return 0;
	}

	public IModelInfo FindModel( string path )
	{
		return null;
	}

	public void PlaySound( string name, Vector? position, Entity source, float level, float pitch, float volume, int channel )
	{
	}

	public void StopSound( string name, Entity source )
	{
	}

	public double GetSoundLength( string name )
	{
		return 0;
	}
}
