// flat pictures that bend the light behind them, like hot air and splashes
import sbox.surface.v1;

public struct SpriteLensPaint
{
	public float4 Color : COLOR0;
	public float4 Others : TEXCOORD8;
	public float Blend : TEXCOORD9;
}

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common ), Stream( Stream.Color ), TwoSided, Blend( BlendMode.Alpha )]
public struct SpriteLens : ISurface
{
	typealias Varyings = SpriteLensPaint;

	[Attribute( "SeenFrame" )] Texture2D SeenFrame;
	[Sampler( Filter.Trilinear, Address.Mirror )] SamplerState g_FrameSampler;
	[Sampler( Filter.Anisotropic, Address.Wrap )] SamplerState g_ShapeSampler;

	[Group( "Look" )] float Strength = 0.1;
	[Group( "Look" )] float Blur = 0;

	Texture2D Bump;

	static const float BLUR_STEP = 1.0 / 512;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Color.rgb = SrgbGammaToLinear( values.Color.rgb );
		values.Others = v.ObjectTangent;
		values.Blend = v.ObjectNormal.x;
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 bump = lerp( i.Sample( Bump, i.Uv, g_ShapeSampler ), i.Sample( Bump, i.Varyings.Others.xy, g_ShapeSampler ), i.Varyings.Blend );
		float share = bump.a * i.Varyings.Color.a;
		float2 screen = i.ScreenUv + ( bump.xy * 2 - 1 ) * Strength * share;

		float3 seen = 0;

		for ( int x = -1; x <= 1; x++ )
		{
			for ( int y = -1; y <= 1; y++ )
			{
				float2 place = screen + float2( x, y ) * Blur * BLUR_STEP;
				seen += SeenFrame.SampleLevel( g_FrameSampler, place, 0 ).rgb;
			}
		}

		o.Albedo = 0;
		o.Emission = seen / 9 * i.Varyings.Color.rgb;
		o.Opacity = share;
		o.Unlit = true;
	}
}
