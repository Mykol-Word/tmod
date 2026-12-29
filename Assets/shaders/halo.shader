// glows around the shape of objects, which halo_shape.shader draws
import sbox.post.v1;

static const int TAPS = 32;
static const float GOLDEN = 2.39996323;
static const float STRENGTH = 4;

// how many times nearer something has to be than the object to cover its glow, so that what it stands on doesn't
static const float2 COVERS = float2( 1.2, 1.4 );

[Blend( BlendMode.Alpha )]
public struct Halo : IPostProcess
{
	Texture2D Shape;
	float4 Seen;
	float4 Hidden;

	// how far it reaches, as a share of the picture's width and height
	float2 Reach;

	public float4 Shade( PostInput i )
	{
		float2 inside = Shape.SampleLevel( g_sBilinearClamp, i.Uv, 0 ).rg;
		float3 near = 0;
		float most = 0;

		for ( int tap = 0; tap < TAPS; tap++ )
		{
			float away = ( tap + 0.5 ) / TAPS;
			float2 way = float2( cos( tap * GOLDEN ), sin( tap * GOLDEN ) );
			float weight = 1 - away;
			near += Shape.SampleLevel( g_sBilinearClamp, i.Uv + way * away * Reach, 0 ).rgb * weight;
			most += weight;
		}

		float distance = near.b / max( near.r + near.g, 0.0001 );
		float covered = smoothstep( COVERS.x, COVERS.y, distance / i.Depth( i.Uv ) );
		float2 seen = float2( near.r * ( 1 - covered ), near.g + near.r * covered );

		float2 glow = saturate( seen / most * STRENGTH ) * float2( Seen.a, Hidden.a );
		float both = max( glow.x + glow.y, 0.0001 );
		return float4( ( Seen.rgb * glow.x + Hidden.rgb * glow.y ) / both, saturate( both ) * saturate( 1 - inside.x - inside.y ) );
	}
}
