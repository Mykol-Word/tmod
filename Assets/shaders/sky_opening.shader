// lets the sky be seen where a map has openings to it, but nothing else that is behind them

#include "sbox/pass.slangh"

Mode( Forward );

#include "sbox/system.slangh" // Keep first in COMMON.
#include "sbox/shading.slangh"

// 0 makes the marked places as far away as the sky, 1 marks where the openings are seen, 2 hides what is behind them
// the engine only gives a view a stencil if the first of these uses it and covers the screen
DynamicCombo( D_STEP, 0..2, Sys( ALL ) );

struct VS_INPUT
{
	float3 vPositionWs : POSITION < Semantic( PosXyz ); >;
};

struct PS_INPUT
{
	float4 vPositionPs : SV_Position;
};

struct PS_OUTPUT
{
	float4 vColor : SV_Target0;

	#if ( D_STEP == 0 )
		float flDepth : SV_Depth;
	#endif
};

RenderState( DepthEnable, true );
RenderState( ColorWriteEnable0, 0 );

#if ( D_STEP == 0 )
	RenderState( CullMode, NONE );
#else
	RenderState( CullMode, BACK );
#endif

#if ( D_STEP == 2 )
	RenderState( DepthWriteEnable, true );
	RenderState( DepthFunc, GREATER_EQUAL );
#else
	RenderState( StencilEnable, true );
	RenderState( StencilRef, 1 );

	#if ( D_STEP == 1 )
		RenderState( DepthWriteEnable, false );
		RenderState( DepthFunc, GREATER_EQUAL );
		RenderState( StencilFunc, ALWAYS );
		RenderState( StencilPassOp, REPLACE );
	#else
		RenderState( DepthWriteEnable, true );
		RenderState( DepthFunc, ALWAYS );
		RenderState( StencilFunc, EQUAL );
		RenderState( StencilPassOp, ZERO );
	#endif
#endif

[shader( "vertex" )] PS_INPUT MainVs( const VS_INPUT i )
{
	PS_INPUT o;

	#if ( D_STEP == 0 )
		o.vPositionPs = float4( i.vPositionWs.xy, 0, 1 );
	#else
		o.vPositionPs = Position3WsToPs( i.vPositionWs );
	#endif

	return o;
}

[shader( "pixel" )] PS_OUTPUT MainPs( PS_INPUT i )
{
	PS_OUTPUT o;
	o.vColor = 0;

	#if ( D_STEP == 0 )
		o.flDepth = 0;
	#endif

	return o;
}
