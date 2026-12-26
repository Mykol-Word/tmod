// the flat pictures particles are made of, which blend from one picture to the next and fade where they meet something
import sbox.surface.v1;

public struct SpriteCardPaint
{
	public float4 Color : COLOR0;
	public float4 Others : TEXCOORD8;
	public float Blend : TEXCOORD9;
}

[Features( FeatureSet.Common ), VertexLayout( VertexLayout.Common ), Stream( Stream.Color ), TwoSided, Blend( BlendMode.Premultiplied )]
public struct SpriteCard : ISurface
{
	typealias Varyings = SpriteCardPaint;

	[Sampler( Filter.Anisotropic, Address.Wrap )] SamplerState g_ShapeSampler;

	[Group( "Look" ), Feature] bool UseAdditiveBlend;

	[Group( "Look" )] float Brightness = 1.0;
	[Group( "Look" )] float SelfBlend = 0.0;

	// 0 for one picture, or 1 more than source's number for how the second is mixed in
	[Group( "Look" )] float SecondMode = 0.0;

	// 1 to show the brighter of two pictures instead of blending them
	[Group( "Look" )] float KeepsBrighter = 0.0;
	[Group( "Look" )] float SoftDistance = 8.0;

	[Srgb] Texture2D Color;

	// how many of the screen's pixels one of these is wide
	[Attribute( "PixelSize" )] float PixelSize = 1.0;

	// what the engine knows of how far away everything solid is
	[Attribute( "DepthChainDownsample" )] Texture2D SceneDepth;

	public void Vertex( inout WorldVertexInput v, inout Varyings values )
	{
		values.Color.rgb = SrgbGammaToLinear( values.Color.rgb );
		values.Others = v.ObjectTangent;
		values.Blend = v.ObjectNormal.x;
	}

	public void Evaluate( SurfaceInput<Varyings> i, inout SurfaceOutput o )
	{
		float4 now = i.Sample( Color, i.Uv, g_ShapeSampler );
		float blend = i.Varyings.Blend;
		float4 next = i.Sample( Color, i.Varyings.Others.xy, g_ShapeSampler );
		float3 weights = float3( 0.3, 0.59, 0.11 );
		float4 color = KeepsBrighter > 0 ? ( dot( now.rgb, weights ) * ( 1 - blend ) > dot( next.rgb, weights ) * blend ? now : next ) : lerp( now, next, blend );

		if ( SecondMode > 0 )
		{
			float4 second = i.Sample( Color, i.Varyings.Others.zw, g_ShapeSampler );

			if ( SecondMode < 1.5 )
				color = ( color + second ) * 0.5;
			else if ( SecondMode < 2.5 )
				color.rgb = second.rgb;
			else
				color.rgb = lerp( color.rgb, second.rgb, second.a );
		}

		float depth = saturate( ( SceneDepth.Load( int3( i.ScreenPosition.xy * PixelSize, 0 ) ).r - i.DepthRange.x ) / ( i.DepthRange.y - i.DepthRange.x ) );
		float4 scene = mul( i.ProjectionToView, float4( 0, 0, depth, 1 ) );
		float behind = -scene.z / scene.w - dot( i.Position - i.Camera, i.CameraDirection );
		float4 paint = i.Varyings.Color;

		float opacity = color.a * paint.a * saturate( behind / max( SoftDistance, 0.01 ) );

		// what only adds light covers nothing behind it
		o.Albedo = color.rgb * paint.rgb * Brightness * ( 1 + SelfBlend * paint.a ) * opacity;
		o.Opacity = UseAdditiveBlend ? 0 : opacity;
		o.Additive = UseAdditiveBlend;
		o.Unlit = true;
	}
}
