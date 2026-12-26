using Vector = System.Numerics.Vector3;

// how the world is seen, with angles as pitch, yaw and roll
public readonly record struct Viewpoint( Vector Position, Vector Angles, float FieldOfView, bool ShowsPlayer );

// what a trace asks: a path, how large what moves along it is, and what it stops at, which is only the map without a filter
public readonly record struct TraceQuery( Vector Start, Vector End, Vector Mins, Vector Maxs, uint Mask, bool IgnoresWorld, System.Func<Entity, bool> Filter );

// where a trace stopped and the name of what that is made of, with no entity if it was the map
public readonly record struct TraceHit( float Fraction, Vector Normal, bool IsHit, bool StartsSolid, Entity Entity, string Texture = "", uint Contents = 0, int SurfaceFlags = 0, string Surface = "" )
{
	// what gmod names all terrain, whatever covers it
	public const string TERRAIN = "**displacement**";
}

// a sound to play: a file, and where or on what, which is nowhere for sounds of the interface
public readonly record struct SoundRequest( string Path )
{
	public Vector? Position { get; init; }
	public LuaEntity Source { get; init; }

	// how far it carries in decibels, how high it is around 100, and how loud from 0 to 1
	public float Level { get; init; } = 75;
	public float Pitch { get; init; } = 100;
	public float Volume { get; init; } = 1;
	public int Channel { get; init; }
}

// something thrown into the world, or broken there: what it looks like, where it is and how fast it flies off
public readonly record struct PieceRequest( string Model, Vector Position, Vector Angles, Vector Velocity )
{
	public Vector Spin { get; init; }
	public int Skin { get; init; }
	public int Body { get; init; }
	public float Scale { get; init; } = 1;
	public Paint Colour { get; init; } = new( 255, 255, 255 );

	// how long it stays
	public float Seconds { get; init; } = 10;
}

// what is known of a model without looking at an entity that has it
public interface IModelInfo
{
	Vector Mins { get; }
	Vector Maxs { get; }
	int SkinCount { get; }
	IReadOnlyList<string> Bones { get; }
	IReadOnlyList<string> Attachments { get; }
	IReadOnlyDictionary<int, SequenceInfo> Sequences { get; }
	IReadOnlyList<(string Name, int Count)> BodyGroups { get; }
	MdlDetails Details { get; }
}

// what the game shows and hides from lua behind: the world as it looks right now
public interface IGameWorld
{
	// where the player looks from, with the horizontal field of view in degrees
	(Vector Position, Vector Angles, float FieldOfView) Eyes { get; }

	// true while the player's own body is drawn
	bool IsPlayerShown { get; }
	bool HidesViewModel { get; set; }

	// true if the map has a small room that is seen as its horizon
	bool HasSkyRoom { get; }

	// the light where the sun does not reach, where 1 is as bright as can be shown
	Vector Shade { get; }

	// where the sun's light goes, or null if there is no sun
	Vector? SunWay { get; }

	// returns about how much light falls on a point
	Vector GetLight( Vector point );

	// fills the air, or clears it
	void SetFog( WorldFog? fog );

	// hides what is far away in the miniature room around the map, or nothing
	void SetSkyFog( WorldFog? fog );

	(Vector Position, Vector Angles) GetPlace( Entity entity );
	Vector GetVelocity( Entity entity );

	// returns the player's flags as of their latest command, given what the server says of them
	int ForeseeFlags( int flags );
	(Vector Position, Vector Angles)? GetBone( LuaEntity entity, string bone );
	(Vector Position, Vector Angles)? GetAttachment( LuaEntity entity, string attachment );

	// leaves a falling body where an entity stands, returning null if it cannot have one
	LuaEntity LeaveBody( LuaEntity entity );
	TraceHit Trace( in TraceQuery query );

	// returns what is in the way of light and movement at a point, as gmod's contents flags
	uint GetContents( Vector point );

	// returns a model, or null if neither the server nor the game has it
	IModelInfo FindModel( string path );

	// returns the sides of the map or of one of its moving parts, by its number
	List<BspFace> GetMapFaces( int model );

	// plays a sound, returning null if there is nothing to hear
	IGameSound PlaySound( in SoundRequest request );
	void StopSound( string name, LuaEntity source );

	// shows what is said as text for some seconds, if the player wants that
	void ShowCaption( string text, float seconds );

	// shows the text there is for a named sound, if the player wants that
	void ShowSoundCaption( string sound, string file );

	// makes a sound that can be played by a name, which starts over from a sample at its end unless that is negative
	void MakeSound( string name, short[] samples, int rate, int loop_start );

	// plays a file or what is at an address without anything stopping it, returning null if that is not possible
	IGameSound OpenSound( string path, bool is_online, bool has_place );
	double GetSoundLength( string name );

	// shows one of gmod's own effects as something of the game's
	void ShowEffect( in EffectRequest request );
	void ShowDecal( in DecalRequest request );

	// throws the pieces a model breaks into, which go away by themselves
	void Break( in PieceRequest request );

	// takes decals off an entity, or off everything within a distance of a place, returning how many there were
	int RemoveDecals( LuaEntity entity );
	int RemoveDecals( Vector place, float distance, int limit );

	// starts one of gmod's particle systems, returning null if it is over at once or unknown
	IGameParticles StartParticles( string name );

	// has a player's body do something, which only others see otherwise
	void PlayGesture( Entity player, PlayerGesture gesture );

	// moves a player's hands, head and body, or ends that if there is no gesture
	void PlayGesture( Entity player, Gesture gesture );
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
	public bool HasSkyRoom => false;
	public Vector Shade => Vector.One;
	public Vector? SunWay => null;

	public Vector GetLight( Vector point )
	{
		return Shade;
	}

	public void SetFog( WorldFog? fog )
	{
	}

	public void SetSkyFog( WorldFog? fog )
	{
	}

	public (Vector Position, Vector Angles) GetPlace( Entity entity )
	{
		return (entity.GetVector( "m_vecOrigin" ), entity.GetVector( "m_angRotation" ));
	}

	public Vector GetVelocity( Entity entity )
	{
		return new Vector( entity.GetFloat( "m_vecVelocity[0]" ), entity.GetFloat( "m_vecVelocity[1]" ), entity.GetFloat( "m_vecVelocity[2]" ) );
	}

	public int ForeseeFlags( int flags )
	{
		return flags;
	}

	public (Vector Position, Vector Angles)? GetBone( LuaEntity entity, string bone )
	{
		return null;
	}

	public (Vector Position, Vector Angles)? GetAttachment( LuaEntity entity, string attachment )
	{
		return null;
	}

	public LuaEntity LeaveBody( LuaEntity entity )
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

	public List<BspFace> GetMapFaces( int model )
	{
		return [];
	}

	public IGameSound PlaySound( in SoundRequest request )
	{
		return null;
	}

	public void ShowCaption( string text, float seconds )
	{
	}

	public void ShowSoundCaption( string sound, string file )
	{
	}

	public void StopSound( string name, LuaEntity source )
	{
	}

	public void MakeSound( string name, short[] samples, int rate, int loop_start )
	{
	}

	public int RemoveDecals( LuaEntity entity )
	{
		return 0;
	}

	public int RemoveDecals( Vector place, float distance, int limit )
	{
		return 0;
	}

	public IGameParticles StartParticles( string name )
	{
		return null;
	}

	public IGameSound OpenSound( string path, bool is_online, bool has_place )
	{
		return null;
	}

	public double GetSoundLength( string name )
	{
		return 0;
	}

	public void ShowEffect( in EffectRequest request )
	{
	}

	public void ShowDecal( in DecalRequest request )
	{
	}

	public void Break( in PieceRequest request )
	{
	}

	public void PlayGesture( Entity player, PlayerGesture gesture )
	{
	}

	public void PlayGesture( Entity player, Gesture gesture )
	{
	}
}
