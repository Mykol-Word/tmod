using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

// a corner of a triangle in the world, with where in the texture it is
public readonly record struct StageCorner( Vector Position, float U, float V, Paint Colour )
{
	// where particles have the picture they turn into, how far they have, and the one that is mixed in
	public (float U, float V) Next { get; init; }
	public (float U, float V) Second { get; init; }
	public float Blend { get; init; }
}

// what a camera of lua's own sees: where it looks from, and which part of the screen it fills
public readonly record struct StageCamera( Vector Position, Vector Angles, float FieldOfView, ScreenRect Area )
{
	// how much of the world fits from top to bottom if everything is seen equally large, or 0 if it is not
	public float FlatHeight { get; init; }
}

// the side of a plane that is seen, which is where its normal points
public readonly record struct StageCut( Vector Normal, float Distance );

// a model where lua wants it drawn
public readonly record struct StageModel( LuaEntity Entity, Vector Position, Vector Angles, float Scale, Paint Colour, LuaMaterial Material )
{
	// what covers only some of its parts, by the numbers of the materials these have
	public IReadOnlyDictionary<int, LuaMaterial> Materials { get; init; }

	// what cuts a part of it off, if anything does
	public StageCut? Cut { get; init; }
}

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
	void DrawTriangles( LuaMaterial material, ReadOnlySpan<StageCorner> corners, bool ignores_depth );

	// draws a shape that is kept, returning false if its triangles have to be drawn instead
	bool DrawMesh( LuaMaterial material, LuaMesh mesh, in Matrix4x4 transform, bool ignores_depth );

	// shows a model in this frame
	void DrawModel( in StageModel model );

	// keeps an entity the server sent from being seen in this frame unless its model is drawn
	void HideModel( LuaEntity entity );

	// puts a glowing line around an entity's model in this frame, which may show through what is in front
	void OutlineModel( LuaEntity entity, Paint colour, float width, bool ignores_depth );

	// lights the world in this frame
	void AddLight( in StageLight light );
}
