using System;
using Vector = System.Numerics.Vector3;

// what a map says about one of its materials, with an average colour in linear light
public sealed record BspMaterial( string Name, Vector Colour, int Width, int Height );

// what covers a surface, with valve's flags about it like that it is sky
public readonly record struct BspCover( string Material, int Flags );

public readonly record struct BspVertex( Vector Position, Vector Normal, Vector Tangent, float TangentSide, float U, float V, float Blend );

// the triangles of one map model that share a material
public sealed class BspSurface
{
	public BspMaterial Material { get; init; }
	public List<BspVertex> Vertices { get; } = new();
	public List<int> Indices { get; } = new();
}
