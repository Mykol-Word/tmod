using Vector = System.Numerics.Vector3;

// a corner of a triangle in the world, with where in the texture it is
public readonly record struct StageCorner( Vector Position, float U, float V, Paint Colour );

// what a camera of lua's own sees: where it looks from, and which part of the screen it fills
public readonly record struct StageCamera( Vector Position, Vector Angles, float FieldOfView, ScreenRect Area );

// a model where lua wants it drawn
public readonly record struct StageModel( LuaEntity Entity, Vector Position, Vector Angles, float Scale, Paint Colour, LuaMaterial Material );

// a light in the world, with its colour where 1 is as bright as a usual lamp
public readonly record struct StageLight( Vector Position, Vector Colour, float Reach )
{
	public Vector Angles { get; init; }

	// how wide it shines in degrees, or 0 for every way
	public float Cone { get; init; }

	// the image it throws, if that is not plain light
	public LuaTexture Texture { get; init; }
	public bool HasShadows { get; init; }
}

// a world gmod's lua draws in
public interface IStage
{
	// returns what flat drawing on a plane goes to, whose x runs along the angles' forward and whose y along their right
	ICanvas AddPlane( Vector position, Vector angles, float scale );

	// draws triangles, each of which is three corners
	void DrawTriangles( LuaMaterial material, StageCorner[] corners, bool ignores_depth );

	// shows a model in this frame
	void DrawModel( in StageModel model );

	// keeps an entity the server sent from being seen in this frame unless its model is drawn
	void HideModel( LuaEntity entity );

	// lights the world in this frame
	void AddLight( in StageLight light );
}
