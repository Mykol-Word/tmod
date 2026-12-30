// spreads bright light out over the picture in steps, each on a picture half as large as the last and then back up
import sbox.compute.v1;

static const int TAKE = 0;
static const int SHRINK = 1;

Texture2D Source;
RWTexture2D<float4> Result;

int Step;
float Exposure;
float Threshold;
float Knee;
float Share;

[Sampler( Filter.Bilinear, Address.Clamp )] SamplerState g_GlowSampler;

float3 Look( float2 uv )
{
	float3 light = Source.SampleLevel( g_GlowSampler, uv, 0 ).rgb;
	return select( isfinite( light ), clamp( light, 0.0, 65504.0 ), 0.0 );
}

float Brightest( float3 light )
{
	return max( light.r, max( light.g, light.b ) );
}

// what is above the threshold, easing in from the knee below it
float3 TakeBright( float3 light )
{
	float brightness = Brightest( light ) * Exposure;
	float eased = clamp( brightness - Threshold + Knee, 0.0, 2.0 * Knee );
	eased = eased * eased / max( 4.0 * Knee, 0.0001 );
	return light * max( eased, brightness - Threshold ) / max( brightness, 0.0001 );
}

// a pixel of an eighth of the picture, where single very bright spots count for less so they do not flicker
float3 Take( float2 uv, float2 texel )
{
	float3 total = 0.0;
	float weights = 0.0;

	for ( int i = 0; i < 4; i++ )
	{
		float2 middle = float2( i & 1, i >> 1 ) * 4.0 - 2.0;
		float3 part = 0.0;

		for ( int j = 0; j < 4; j++ )
		{
			part += TakeBright( Look( uv + ( middle + float2( j & 1, j >> 1 ) * 2.0 - 1.0 ) * texel ) ) * 0.25;
		}

		float weight = 1.0 / ( 1.0 + Brightest( part ) * Exposure );
		total += part * weight;
		weights += weight;
	}

	return total / weights;
}

// nine places around a pixel, where nearer ones count for more
float3 Blur( float2 uv, float2 spacing )
{
	float3 total = 0.0;

	for ( int y = -1; y <= 1; y++ )
	{
		for ( int x = -1; x <= 1; x++ )
		{
			total += Look( uv + float2( x, y ) * spacing ) * float( ( 2 - abs( x ) ) * ( 2 - abs( y ) ) );
		}
	}

	return total / 16.0;
}

float3 Shrink( float2 uv, float2 texel )
{
	float3 near = Look( uv + float2( -1, -1 ) * texel ) + Look( uv + float2( 1, -1 ) * texel ) + Look( uv + float2( -1, 1 ) * texel ) + Look( uv + float2( 1, 1 ) * texel );
	return near * 0.125 + Blur( uv, texel * 2.0 ) * 0.5;
}

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	uint width, height;
	Result.GetDimensions( width, height );

	if ( id.x >= width || id.y >= height )
		return;

	float2 uv = ( float2( id.xy ) + 0.5 ) / float2( width, height );
	uint source_width, source_height;
	Source.GetDimensions( source_width, source_height );
	float2 texel = 1.0 / float2( source_width, source_height );

	if ( Step == TAKE )
		Result[id.xy] = float4( Take( uv, texel ), 1.0 );
	else if ( Step == SHRINK )
		Result[id.xy] = float4( Shrink( uv, texel ), 1.0 );
	else
		Result[id.xy] = float4( lerp( Result[id.xy].rgb, Blur( uv, texel ), Share ), 1.0 );
}
