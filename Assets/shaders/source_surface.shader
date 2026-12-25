// what source engine materials look like under s&box's lighting, with their masks turned into roughness and glow
import sbox.surface.v1;

public struct SourceSurfacePaint
{
	public float4 Blend : COLOR0;
}

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common ), Stream( Stream.Color )]
public struct SourceSurface : ISurface
{
	typealias Varyings = SourceSurfacePaint;

	[Sampler( Filter.Anisotropic, Address.Wrap )] SamplerState g_SourceSampler;

	[Group( "Look" ), Feature, AlphaTest] bool UseAlphaTest;
	[Group( "Look" ), Feature, Blend( BlendMode.Alpha )] bool UseTranslucent;
	[Group( "Look" ), Feature, Blend( BlendMode.Additive )] bool UseAdditiveBlend;
	[Group( "Look" ), Feature, TwoSided] bool RenderBackfaces;
	[Group( "Look" ), Feature] bool UseUnlit;

	// a second layer shown by the alpha painted on a map's terrain
	[Group( "Look" ), Feature] bool UseBlendLayer;

	[Srgb, Opacity] Texture2D Color;
	[Srgb] Texture2D ColorB;
	Texture2D Normal;

	[Group( "Color" )] float3 Tint = 1;

	// whether the entity chooses the tint instead, and whether the colour's alpha says where any tint shows
	[Group( "Color" )] float TintFromEntity = 0;
	[Group( "Color" )] float TintFromAlpha = 0;
	[Attribute( "EntityTint" )] float3 EntityTint = float3( 1, 1, 1 );

	[Group( "Color" )] float OpacityScale = 1;
	[Group( "Color" )] float AlphaTestReference = 0.5;

	// roughness where the shine mask is black and where it is white
	[Group( "Shine" )] float RoughnessDull = 0.85;
	[Group( "Shine" )] float RoughnessShiny = 0.85;

	// which alpha holds the shine mask: 0 none, 1 the normal map's, 2 the colour's
	[Group( "Shine" )] float ShineSource = 0;
	[Group( "Shine" )] float Metalness = 0;

	// how much the colour glows where its alpha is white
	[Group( "Glow" )] float3 GlowTint = 0;

	// the plane nothing is seen behind: where its front points, and how far along that it is
	[Attribute( "CutPlane" )] float4 CutPlane = float4( 0, 0, 0, 0 );

	// flattens what is behind the plane onto it, which every pass agrees on
	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		v.Position -= CutPlane.xyz * min( dot( v.Position, CutPlane.xyz ) - CutPlane.w, 0 );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 color = i.Sample( Color, i.Uv, g_SourceSampler );
		float4 normal = i.Sample( Normal, i.Uv, g_SourceSampler );

		if ( UseBlendLayer )
			color = lerp( color, i.Sample( ColorB, i.Uv, g_SourceSampler ), saturate( i.Varyings.Blend.a ) );

		float3 bump = normalize( normal.xyz * 2.0 - 1.0 );
		float shine = ShineSource > 1.5 ? color.a : ShineSource > 0.5 ? normal.a : 1.0;

		float3 tint = TintFromEntity > 0.5 ? EntityTint : Tint;
		tint = lerp( float3( 1, 1, 1 ), tint, TintFromAlpha > 0.5 ? color.a : 1.0 );

		o.Albedo = color.rgb * tint * i.VertexTint.rgb;
		o.Normal = TransformNormal( bump, i.Normal, i.TangentU, i.TangentV );
		o.Roughness = lerp( RoughnessDull, RoughnessShiny, shine );
		o.Metalness = Metalness * shine;
		o.Emission = color.rgb * color.a * GlowTint;
		o.Opacity = UseAlphaTest || UseTranslucent ? color.a * OpacityScale * i.VertexTint.a : i.VertexTint.a;
		o.AlphaTestReference = AlphaTestReference;
		o.Additive = UseAdditiveBlend;
		o.Unlit = UseUnlit;
	}
}
