// changes the finished picture as gmod's own effects do, counting colours as they are on the screen
import sbox.post.v1;

static const int SHARPEN = 0;
static const int OUTLINE = 1;
static const int SUNBEAMS = 2;
static const int PATTERN = 3;
static const int TOYTOWN = 4;
static const int BLOOM = 5;
static const int FOCUS = 6;
static const int TAPS = 48;
static const int BEAM_TAPS = 40;
static const float GOLDEN = 2.39996323;
static const float PATTERN_ROWS = 8;

// the distance gmod counts as 1
static const float DEPTH_RANGE = 4096;
static const float3 LIGHTNESS = float3( 0.299, 0.587, 0.114 );

public struct ScreenPass : IPostProcess
{
	int Kind;
	float Amount;
	float Threshold;
	float2 Size;
	float2 Place;
	float3 Tint;
	float Vividness;
	Texture2D Image;

	public float4 Shade( PostInput i )
	{
		float4 scene = i.Scene( i.Uv );
		float3 old = SrgbLinearToGamma( saturate( scene.rgb ) );
		float3 shown = old;

		if ( Kind == SHARPEN )
			shown = old + ( old * 4 - Around( i ) ) * Amount * 0.25;
		else if ( Kind == OUTLINE )
			shown = old * step( Edge( i ), Threshold );
		else if ( Kind == SUNBEAMS )
			shown = old + Beams( i ) * Amount;
		else if ( Kind == PATTERN )
			shown = Pattern( i.Uv, dot( old, LIGHTNESS ) );
		else if ( Kind == TOYTOWN )
			shown = Blur( i, Size * 5 * saturate( max( Threshold - i.Uv.y, i.Uv.y - 1 + Threshold ) / max( Threshold, 0.001 ) ), 0 );
		else if ( Kind == BLOOM )
			shown = old + Vivid( Blur( i, Size, Threshold ) * Amount ) * Tint;
		else if ( Kind == FOCUS )
			shown = Blur( i, Unsharpness( i.Depth( i.Uv ) ), 0 );
		else
			return float4( lerp( scene.rgb, Image.SampleLevel( g_sBilinearClamp, i.Uv, 0 ).rgb, Amount ), scene.a );

		return float4( SrgbGammaToLinear( saturate( shown ) ), scene.a );
	}
}

float3 Look( PostInput i, float2 uv )
{
	return SrgbLinearToGamma( saturate( i.SceneColor( uv ) ) );
}

float3 Around( PostInput i )
{
	return Look( i, i.Uv + Size ) + Look( i, i.Uv - Size ) + Look( i, i.Uv + Size * float2( 1, -1 ) ) + Look( i, i.Uv + Size * float2( -1, 1 ) );
}

float Light( PostInput i, float x, float y )
{
	return dot( Look( i, i.Uv + Size * float2( x, y ) ), LIGHTNESS );
}

float Edge( PostInput i )
{
	float across = Light( i, 1, -1 ) + Light( i, 1, 0 ) * 2 + Light( i, 1, 1 ) - Light( i, -1, -1 ) - Light( i, -1, 0 ) * 2 - Light( i, -1, 1 );
	float down = Light( i, -1, 1 ) + Light( i, 0, 1 ) * 2 + Light( i, 1, 1 ) - Light( i, -1, -1 ) - Light( i, 0, -1 ) * 2 - Light( i, 1, -1 );
	return length( float2( across, down ) );
}

// what is left of the bright places near the sun, smeared away from it
float3 Beams( PostInput i )
{
	float3 sum = 0;

	for ( int k = 0; k < BEAM_TAPS; k++ )
	{
		float2 uv = lerp( i.Uv, Place, ( k + 0.5 ) / BEAM_TAPS );
		float near = saturate( 1 - length( ( uv - Place ) / max( Size, 0.0001 ) ) );
		sum += max( Look( i, uv ) - Threshold, 0 ) * near;
	}

	return sum / BEAM_TAPS * 8;
}

float3 Pattern( float2 uv, float light )
{
	float2 place = uv * Size;
	float row = min( floor( light * PATTERN_ROWS ), PATTERN_ROWS - 1 );
	float2 image = float2( frac( place.x ), ( row + frac( place.y * PATTERN_ROWS ) ) / PATTERN_ROWS );
	return SrgbLinearToGamma( Image.SampleLevel( g_sPointClamp, image, 0 ).rgb );
}

float3 Vivid( float3 colour )
{
	return max( lerp( dot( colour, LIGHTNESS ).xxx, colour, Vividness ), 0 );
}

// how far a pixel is spread, which is more the further it is from the distance that is sharp
float2 Unsharpness( float depth )
{
	float reach = saturate( abs( depth / DEPTH_RANGE - Threshold ) * Vividness );
	return float2( g_vViewportSize.y / g_vViewportSize.x, 1 ) * Amount * 0.002 * reach;
}

// the average of what is brighter than something around a place, less the further away it is
float3 Blur( PostInput i, float2 reach, float dark )
{
	float3 sum = 0;
	float weights = 0;

	for ( int k = 0; k < TAPS; k++ )
	{
		float far = sqrt( ( k + 0.5 ) / TAPS );
		float2 way;
		sincos( k * GOLDEN, way.y, way.x );
		float weight = exp( -2 * far * far );
		sum += max( Look( i, i.Uv + way * far * reach * 2 ) - dark, 0 ) * weight;
		weights += weight;
	}

	return sum / weights;
}
