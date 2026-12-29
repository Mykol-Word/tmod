// draws an object flat, red where it is seen and green where something is in front of it, with its distance in blue

#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth );

#include "sbox/common_features.slangh"
#include "sbox/shared.slangh"

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
};

#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput i )
{
	return FinalizeVertex( ProcessVertex( i ) );
}

#include "sbox/view.slangh"
#include "sbox/classes/depth.slangh"

RenderState( DepthWriteEnable, true );
RenderState( DepthEnable, true );
RenderState( ColorWriteEnable0, RGBA );
RenderState( CullMode, NONE );

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target
{
	// towards the camera a little, so that an object does not hide itself
	float own = i.vPositionSs.z + fwidth( i.vPositionSs.z );
	float nearest = Depth::GetNormalized( i.vPositionSs.xy - g_vViewportOffset );
	return float4( nearest < own ? float2( 1, 0 ) : float2( 0, 1 ), Depth::Linearize( i.vPositionSs.z ), 1 );
}
