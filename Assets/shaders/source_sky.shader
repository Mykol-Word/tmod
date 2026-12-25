// a source engine sky: six pictures around the map, or gmod's painted one with its fading colours, horizon, sun, clouds and stars

#include "sbox/pass.slangh"

Mode( Forward );

#include "sbox/system.slangh" // Keep first in COMMON.
#include "sbox/shading.slangh"
#include "sbox/math.slangh"
#include "sbox/sky.slangh"

struct VS_INPUT
{
	float4 vPositionOs : POSITION < Semantic( PosXyz ); >;
};

struct PS_INPUT
{
	float3 vDirection : TEXCOORD0;
	float4 vPositionPs : SV_Position;
};

struct PS_OUTPUT
{
	float4 vColor : SV_Target0;
};

BoolAttribute( sky, true );
RenderState( CullMode, NONE );
RenderState( DepthWriteEnable, false );
RenderState( DepthEnable, true );
RenderState( DepthFunc, GREATER_EQUAL );

SamplerState g_sEdges < Filter( ANISO ); AddressU( CLAMP ); AddressV( CLAMP ); >;
SamplerState g_sTiled < Filter( ANISO ); AddressU( WRAP ); AddressV( WRAP ); >;

// what the engine takes the sky's own light from
CreateInputTextureCube( SkyTexture, Srgb, 8, "", "", "Texture", Default3( 1.0, 1.0, 1.0 ) );
CreateTextureCube( g_tSkyTexture ) < Channel( RGB, Box( SkyTexture ), Linear ); OutputFormat( RGBA16161616F ); SrgbRead( false ); >;

CreateInputTexture2D( Right, Srgb, 8, "", "", "Texture", Default3( 0.0, 0.0, 0.0 ) );
CreateTexture2D( g_tRight ) < Channel( RGB, Box( Right ), Srgb ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;
CreateInputTexture2D( Left, Srgb, 8, "", "", "Texture", Default3( 0.0, 0.0, 0.0 ) );
CreateTexture2D( g_tLeft ) < Channel( RGB, Box( Left ), Srgb ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;
CreateInputTexture2D( Back, Srgb, 8, "", "", "Texture", Default3( 0.0, 0.0, 0.0 ) );
CreateTexture2D( g_tBack ) < Channel( RGB, Box( Back ), Srgb ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;
CreateInputTexture2D( Front, Srgb, 8, "", "", "Texture", Default3( 0.0, 0.0, 0.0 ) );
CreateTexture2D( g_tFront ) < Channel( RGB, Box( Front ), Srgb ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;
CreateInputTexture2D( Up, Srgb, 8, "", "", "Texture", Default3( 0.0, 0.0, 0.0 ) );
CreateTexture2D( g_tUp ) < Channel( RGB, Box( Up ), Srgb ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;
CreateInputTexture2D( Down, Srgb, 8, "", "", "Texture", Default3( 0.0, 0.0, 0.0 ) );
CreateTexture2D( g_tDown ) < Channel( RGB, Box( Down ), Srgb ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;
CreateInputTexture2D( Pattern, Srgb, 8, "", "", "Texture", Default3( 0.0, 0.0, 0.0 ) );
CreateTexture2D( g_tPattern ) < Channel( RGB, Box( Pattern ), Srgb ); OutputFormat( RGBA8888 ); SrgbRead( true ); >;

// how much of a side's height its picture covers, from the top
float g_flSideHeight < Default( 1 ); >;
float g_flIsPainted < Default( 1 ); >;

float3 g_vTopColor < Default3( 0.2, 0.5, 1.0 ); >;
float3 g_vBottomColor < Default3( 0.8, 1.0, 1.0 ); >;
float g_flFadeBias < Default( 1 ); >;
float g_flBrightness < Default( 0.66 ); >;
float3 g_vDuskColor < Default3( 1.0, 0.2, 0.0 ); >;
float g_flDuskScale < Default( 1 ); >;
float g_flDuskIntensity < Default( 0 ); >;
float3 g_vGlowDirection < Default3( 0, 0, 1 ); >;
float3 g_vGlowColor < Default3( 0, 0, 0 ); >;
float g_flGlowSize < Default( 0 ); >;

// the disc of the map's sun
float3 g_vSunDirection < Default3( 0, 0, 1 ); >;
float3 g_vSunColor < Default3( 0, 0, 0 ); >;

// 0 nothing, 1 a texture, 2 clouds, 3 stars
float g_flPattern < Default( 0 ); >;
float g_flPatternLayers < Default( 1 ); >;
float g_flPatternScale < Default( 1 ); >;
float g_flPatternFade < Default( 1 ); >;
float g_flPatternPlace < Default( 0 ); >;

float Random( float2 place )
{
	float3 mixed = frac( float3( place.xyx ) * 0.1031 );
	mixed += dot( mixed, mixed.yzx + 33.33 );
	return frac( ( mixed.x + mixed.y ) * mixed.z );
}

float Noise( float2 place )
{
	float2 cell = floor( place );
	float2 part = place - cell;
	part = part * part * ( 3.0 - 2.0 * part );
	float near = lerp( Random( cell ), Random( cell + float2( 1, 0 ) ), part.x );
	float far = lerp( Random( cell + float2( 0, 1 ) ), Random( cell + float2( 1, 1 ) ), part.x );
	return lerp( near, far, part.y );
}

// how thick the clouds are at a place
float Clouds( float2 place )
{
	float amount = 0;
	float strength = 0.5;

	// drawn out along the wind, and bent by a coarser noise
	place = place * float2( 1.0, 1.6 ) + Noise( place * 0.7 ) * 1.2;

	for ( int i = 0; i < 6; i++ )
	{
		amount += Noise( place ) * strength;
		place = place * 2.03 + float2( 17.1, 9.2 );
		strength *= 0.5;
	}

	return smoothstep( 0.48, 0.85, amount );
}

float Stars( float2 place )
{
	place *= 60;
	float2 cell = floor( place );
	float chance = Random( cell );
	float2 middle = float2( Random( cell + 7.3 ), Random( cell + 3.1 ) ) * 0.6 + 0.2;
	return step( 0.94, chance ) * smoothstep( 0.16, 0.0, length( place - cell - middle ) ) * ( 0.4 + 2.0 * frac( chance * 91.7 ) );
}

float3 Paint( float3 direction )
{
	float height = saturate( direction.z );
	float3 color = lerp( g_vBottomColor, g_vTopColor, pow( max( height, 0.0001 ), g_flFadeBias ) );
	color += g_vDuskColor * g_flDuskIntensity * pow( saturate( 1.0 - height / max( g_flDuskScale, 0.001 ) ), 6 ) * 0.5;

	if ( g_flGlowSize > 0 )
		color += g_vGlowColor * pow( saturate( dot( direction, g_vGlowDirection ) ), 64.0 / ( g_flGlowSize * g_flGlowSize ) );

	if ( g_flPattern > 0.5 && direction.z > 0 )
	{
		float2 place = direction.xy / ( direction.z + 0.15 );
		float shown = pow( height, max( g_flPatternFade, 0.01 ) );

		for ( int i = 0; i < (int)g_flPatternLayers; i++ )
		{
			float2 at = place * g_flPatternScale / ( i + 1 ) + g_flPatternPlace / ( i + 1 );

			if ( g_flPattern > 2.5 )
				color += Stars( at ) * shown;
			else if ( g_flPattern > 1.5 )
				color = lerp( color, max( g_vBottomColor, g_vTopColor ) * 1.1, Clouds( at * 0.6 ) * shown * 0.8 );
			else
				color += g_tPattern.Sample( g_sTiled, at ).rgb * shown;
		}
	}

	return color * g_flBrightness;
}

// turns a side's own directions into a place on its picture
float2 OnSide( float across, float up, float depth )
{
	float2 uv = float2( across, -up ) / depth * 0.5 + 0.5;
	return float2( uv.x, uv.y / g_flSideHeight );
}

float2 OnEnd( float across, float up, float depth )
{
	return float2( across, -up ) / depth * 0.5 + 0.5;
}

float3 Pictures( float3 d )
{
	float3 size = abs( d );

	if ( size.z >= size.x && size.z >= size.y )
		return d.z > 0 ? g_tUp.SampleLevel( g_sEdges, OnEnd( -d.y, -d.x, size.z ), 0 ).rgb : g_tDown.SampleLevel( g_sEdges, OnEnd( -d.y, d.x, size.z ), 0 ).rgb;

	if ( size.x >= size.y )
		return d.x > 0 ? g_tRight.SampleLevel( g_sEdges, OnSide( -d.y, d.z, size.x ), 0 ).rgb : g_tLeft.SampleLevel( g_sEdges, OnSide( d.y, d.z, size.x ), 0 ).rgb;

	return d.y > 0 ? g_tBack.SampleLevel( g_sEdges, OnSide( d.x, d.z, size.y ), 0 ).rgb : g_tFront.SampleLevel( g_sEdges, OnSide( -d.x, d.z, size.y ), 0 ).rgb;
}

[shader( "vertex" )] PS_INPUT MainVs( const VS_INPUT i )
{
	PS_INPUT o;
	o.vDirection = ComputeSkyLookupInterpolant( i.vPositionOs.xyz, false );
	o.vPositionPs = Position3WsToPs( g_vCameraPositionWs.xyz + i.vPositionOs.xyz * ( g_flNearPlane + g_flFarPlane ) );
	return o;
}

[shader( "pixel" )] PS_OUTPUT MainPs( PS_INPUT i )
{
	float3 direction = normalize( i.vDirection );
	float3 color = g_flIsPainted > 0.5 ? Paint( direction ) : Pictures( direction );
	float towards = saturate( dot( direction, g_vSunDirection ) );
	color = lerp( color, g_vSunColor * 1.1, saturate( pow( towards, 90 ) * 0.25 + pow( towards, 2000 ) * 0.6 ) ) + g_vSunColor * smoothstep( 0.9994, 0.9998, towards ) * 8.0;

	PS_OUTPUT o;
	o.vColor = float4( max( color, 0.0 ), 1 );
	return o;
}
