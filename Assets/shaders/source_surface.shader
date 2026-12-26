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

	// a fine pattern over the colour that shows up close
	[Group( "Look" ), Feature] bool UseDetail;

	[Srgb, Opacity] Texture2D Color;
	[Srgb] Texture2D ColorB;
	Texture2D Normal;
	Texture2D NormalB;

	// where the second layer shows first in green, and how softly it starts in red
	Texture2D BlendMask;
	Texture2D Detail;

	[Group( "Color" )] float3 Tint = 1;

	// the second layer's own tint, on top of the other
	[Group( "Color" )] float3 TintB = 1;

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

	// how often the first layer repeats for each repeat of the surface's own texture
	[Group( "Look" )] float2 Tiles = 1;

	// how many times a second the first layer passes by
	[Group( "Look" )] float2 Scroll = 0;

	[Group( "Look" )] float HasBlendMask = 0;
	[Group( "Look" )] float2 DetailScale = 4;
	[Group( "Look" )] float DetailStrength = 1;

	// what the normal map holds: 0 three directions, 1 two with something else in blue, 2 two turned by 45 degrees with roughness in blue, 3 how much light comes from each of source's three directions
	[Group( "Shine" )] float NormalPacking = 0;
	[Group( "Shine" )] float NormalPackingB = 0;

	// how much the colour glows where its alpha is white
	[Group( "Glow" )] float3 GlowTint = 0;

	// the plane nothing is seen behind: where its front points, and how far along that it is
	[Attribute( "CutPlane" )] float4 CutPlane = float4( 0, 0, 0, 0 );

	// flattens what is behind the plane onto it, which every pass agrees on
	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		v.Position -= CutPlane.xyz * min( dot( v.Position, CutPlane.xyz ) - CutPlane.w, 0 );
	}

	float3 UnpackNormal( float3 texel, float packing )
	{
		float2 flat = texel.rg * 2.0 - 1.0;

		if ( packing > 2.5 )
			return normalize( float3( ( texel.r * 2.0 - texel.g - texel.b ) / 2.449490, ( texel.g - texel.b ) / 1.414214, max( texel.r + texel.g + texel.b, 0.01 ) / 1.732051 ) );

		if ( packing > 1.5 )
		{
			float2 turned = float2( texel.r + texel.g - 1.0, texel.r - texel.g );
			return normalize( float3( turned, 1.0 - abs( turned.x ) - abs( turned.y ) ) );
		}

		return normalize( float3( flat, packing > 0.5 ? sqrt( saturate( 1.0 - dot( flat, flat ) ) ) : texel.b * 2.0 - 1.0 ) );
	}

	// turns a bump the way a surface faces, or leaves it flat where a model does not say which way its texture runs
	float3 PlaceNormal( float3 bump, float3 normal, float3 along, float3 across )
	{
		if ( min( dot( along, along ), dot( across, across ) ) > 0.0001 )
			return TransformNormal( bump, normal, along, across );

		return normal;
	}

	// makes bumps too small to see on their own a wider, softer shine instead of sparkles
	float SpreadShine( float roughness, float3 normal )
	{
		float3 across = ddx( normal );
		float3 down = ddy( normal );
		float spread = min( ( dot( across, across ) + dot( down, down ) ) * 0.5, 0.18 );
		return sqrt( sqrt( saturate( pow( roughness, 4.0 ) + spread ) ) );
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float2 place = i.Uv * Tiles + Scroll * i.Time;
		float4 color = i.Sample( Color, place, g_SourceSampler );
		float4 normal = i.Sample( Normal, place, g_SourceSampler );

		float3 bump = UnpackNormal( normal.rgb, NormalPacking );
		float roughness = normal.b;

		if ( UseBlendLayer )
		{
			float blend = saturate( i.Varyings.Blend.a );
			float4 mask = i.Sample( BlendMask, i.Uv, g_SourceSampler );
			float3 second = i.Sample( NormalB, i.Uv, g_SourceSampler ).rgb;

			if ( HasBlendMask > 0.5 )
				blend = smoothstep( saturate( mask.g - mask.r ), saturate( mask.g + mask.r ) + 0.001, blend );

			color = lerp( color, i.Sample( ColorB, i.Uv, g_SourceSampler ) * float4( TintB, 1 ), blend );
			bump = normalize( lerp( bump, UnpackNormal( second, NormalPackingB ), blend ) );
			roughness = lerp( roughness, NormalPackingB > 1.5 && NormalPackingB < 2.5 ? second.b : RoughnessDull, blend );
		}

		// source stores the pattern as it looks, with the middle grey changing nothing
		if ( UseDetail )
			color.rgb *= lerp( float3( 1, 1, 1 ), i.Sample( Detail, i.Uv * DetailScale, g_SourceSampler ).rgb * 2.0, DetailStrength );

		float shine = ShineSource > 1.5 ? color.a : ShineSource > 0.5 ? normal.a : 1.0;

		float3 tint = TintFromEntity > 0.5 ? EntityTint : Tint;
		tint = lerp( float3( 1, 1, 1 ), tint, TintFromAlpha > 0.5 ? color.a : 1.0 );

		o.Albedo = color.rgb * tint * i.VertexTint.rgb;
		o.Normal = PlaceNormal( bump, i.Normal, i.TangentU, i.TangentV );
		o.Roughness = lerp( RoughnessDull, RoughnessShiny, shine );
		o.Metalness = Metalness * shine;

		if ( NormalPacking > 1.5 && NormalPacking < 2.5 )
			o.Roughness = roughness;

		o.Roughness = SpreadShine( o.Roughness, o.Normal );
		o.Emission = color.rgb * color.a * GlowTint;
		o.Opacity = UseAlphaTest || UseTranslucent ? color.a * OpacityScale * i.VertexTint.a : i.VertexTint.a;
		o.AlphaTestReference = AlphaTestReference;
		o.Additive = UseAdditiveBlend;
		o.Unlit = UseUnlit;
	}
}
