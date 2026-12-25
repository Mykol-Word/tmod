using System;
using Vector = System.Numerics.Vector3;

// what a map says about one of its materials, with an average colour in linear light
public sealed record BspMaterial( string Name, Vector Colour, int Width, int Height );

// what covers a surface, with valve's flags about it like that it is sky
public readonly record struct BspCover( string Material, int Flags );

// the light coordinates are in squares of the map's light sheet
public readonly record struct BspVertex( Vector Position, Vector Normal, Vector Tangent, float TangentSide, float U, float V, float Blend, float LightU, float LightV );

// a triangle light bounces off, or comes through if it is sky
public readonly record struct BspLitTriangle( BspVertex A, BspVertex B, BspVertex C, Vector Colour, bool IsSky );

// a flat side of the map or of one of its moving parts, whose corners go around it
public sealed record BspFace( BspCover Cover, Vector Normal, float Distance, IReadOnlyList<Vector> Corners );

// the triangles of one map model that share a material and are all walls or all floors and ceilings
public sealed class BspSurface
{
	public BspMaterial Material { get; init; }
	public bool IsFlat { get; init; }
	public List<BspVertex> Vertices { get; } = new();
	public List<int> Indices { get; } = new();
}
