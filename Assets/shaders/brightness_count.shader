// counts how many points of the picture have each brightness, in even steps of its logarithm
import sbox.compute.v1;

Texture2D ColorBuffer;
RWStructuredBuffer<uint> Counts;

float2 Points;
float2 Middle;
float Darkest;
float StepsPerDoubling;
int Steps;

[numthreads( 8, 8, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	uint width, height;
	ColorBuffer.GetDimensions( width, height );

	if ( id.x >= uint( Points.x ) || id.y >= uint( Points.y ) )
		return;

	float2 place = 0.5 + ( ( float2( id.xy ) + 0.5 ) / Points - 0.5 ) * Middle;
	float3 light = max( ColorBuffer.Load( int3( place * float2( width, height ), 0 ) ).rgb, 0.0 );
	float brightness = log2( max( dot( light, float3( 0.2125, 0.7154, 0.0721 ) ), 0.000001 ) );
	int step = clamp( int( ( brightness - Darkest ) * StepsPerDoubling ), 0, Steps - 1 );
	InterlockedAdd( Counts[step], 1u );
}
