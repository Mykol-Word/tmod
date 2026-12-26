// what source's refract materials look like: clear surfaces that bend what is behind them, like falling water and thick glass
import sbox.surface.v1;

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common ), Translucent, ShaderFlag( "translucent" ), ShaderFlag( "bWantsFBCopyTexture" )]
public struct SourceLens : ISurface
{
	[Engine( EngineResource.FrameBufferCopy )] Texture2D Behind;
	[Sampler( Filter.Trilinear, Address.Mirror )] SamplerState g_BehindSampler;
	[Sampler( Filter.Anisotropic, Address.Wrap )] SamplerState g_SourceSampler;

	[Group( "Look" ), Feature, TwoSided] bool RenderBackfaces;

	Texture2D Normal;

	[Group( "Look" )] float3 Tint = 1;
	[Group( "Look" )] float Strength = 0.1;

	// how many steps smaller the picture behind is seen, which blurs it
	[Group( "Look" )] float Blur = 0;

	// how many times a second the bumps pass by
	[Group( "Look" )] float2 Scroll = 0;

	public void Evaluate( SurfaceInput i, inout SurfaceOutput o )
	{
		float4 bump = i.Sample( Normal, i.Uv + Scroll * i.Time, g_SourceSampler );
		float2 screen = i.ScreenUv + ( bump.xy * 2.0 - 1.0 ) * Strength * bump.a;

		o.Albedo = 0;
		o.Emission = Behind.SampleLevel( g_BehindSampler, screen * i.FrameBufferUvScale, Blur ).rgb * Tint;
		o.Normal = i.Normal;
		o.Opacity = 1;
		o.Unlit = true;
	}
}
