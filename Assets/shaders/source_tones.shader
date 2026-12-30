// shows light as source does, the same up to bright tones, but easing into white where source cuts it off
import sbox.post.v1;

public struct SourceTones : IPostProcess
{
	// where the easing starts, with 1 as white
	float Knee = 0.6;

	// what bright light spreads over the picture, and how strongly
	Texture2D Glow;
	float GlowStrength = 0.0;

	[Sampler( Filter.Bilinear, Address.Clamp )] SamplerState g_GlowSampler;

	public float4 Shade( PostInput i )
	{
		float4 frame = i.Scene( i.Uv );
		float3 light = ( max( frame.rgb, 0.0 ) + Glow.SampleLevel( g_GlowSampler, i.Uv, 0 ).rgb * GlowStrength ) * g_flToneMapScalarLinear;
		float room = 1.0 - Knee;
		float3 eased = Knee + room * ( 1.0 - exp( -( light - Knee ) / room ) );
		return float4( lerp( light, eased, step( Knee, light ) ), frame.a );
	}
}
