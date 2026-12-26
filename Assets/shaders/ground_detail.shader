// the flat pictures of grass and pebbles on a map's ground, which turn to whoever looks and shrink away in the distance
import sbox.surface.v1;

public struct GroundDetailPaint
{
	public float Strength : TEXCOORD8;
}

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common ), TwoSided, AlphaTest]
public struct GroundDetail : ISurface
{
	typealias Varyings = GroundDetailPaint;

	[Sampler( Filter.Anisotropic, Address.Clamp )] SamplerState g_CardSampler;
	[Srgb, Opacity] Texture2D Color;

	// how far away they start to vanish, and where they are gone
	[Attribute( "DetailFade" )] float2 DetailFade = float2( 800, 1200 );

	// the tangent holds where a corner is, in the world or, if its last number is above 0, across and up what faces the camera
	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		float3 way = v.Camera - v.Position;
		values.Strength = saturate( ( DetailFade.y - length( way ) ) / max( DetailFade.y - DetailFade.x, 1 ) );
		float3 corner = v.ObjectTangent.xyz;

		if ( v.ObjectTangent.w > 0.5 )
		{
			if ( v.ObjectTangent.w > 1.5 )
				way.z = 0;

			way = normalize( way );
			float3 right = normalize( cross( way, float3( 0, 0, 1 ) ) );
			corner = right * corner.x + cross( right, way ) * corner.y;
		}

		v.Position += values.Strength > 0 ? corner : float3( 0, 0, 0 );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, i.Uv, g_CardSampler );

		// lit like the ground they stand on
		o.Albedo = color.rgb;
		o.Normal = float3( 0, 0, 1 );
		o.Roughness = 1;
		o.Specular = false;
		o.Opacity = color.a * i.Varyings.Strength;
		o.AlphaTestReference = 0.4;
	}
}
