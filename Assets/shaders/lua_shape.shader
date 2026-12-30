// flat shapes lua draws in the world: an image times the colour of each corner, without any light
import sbox.surface.v1;

public struct LuaShapePaint
{
	public float4 Color : COLOR0;
}

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common ), Stream( Stream.Color ), TwoSided, Blend( BlendMode.Alpha )]
public struct LuaShape : ISurface
{
	typealias Varyings = LuaShapePaint;

	[Sampler( Filter.Anisotropic, Address.Wrap )] SamplerState g_ShapeSampler;

	[Group( "Look" ), Feature, Blend( BlendMode.Additive )] bool UseAdditiveBlend;

	[Srgb] Texture2D Color;

	// where a shape that was kept is put, as what is left of a matrix without its last column
	[Attribute( "ShapeX" )] float4 g_vShapeX = float4( 1, 0, 0, 0 );
	[Attribute( "ShapeY" )] float4 g_vShapeY = float4( 0, 1, 0, 0 );
	[Attribute( "ShapeZ" )] float4 g_vShapeZ = float4( 0, 0, 1, 0 );

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		float4 place = float4( v.Position, 1 );
		v.Position = float3( dot( g_vShapeX, place ), dot( g_vShapeY, place ), dot( g_vShapeZ, place ) );
		values.Color.rgb = SrgbGammaToLinear( values.Color.rgb );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, i.Uv, g_ShapeSampler ) * i.Varyings.Color;

		o.Albedo = color.rgb;
		o.Opacity = color.a;
		o.Additive = UseAdditiveBlend;
		o.Unlit = true;
	}
}
