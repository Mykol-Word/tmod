// lays the smoke and fire that were drawn at a lower resolution over the picture
import sbox.pass.v1;

struct LayerVertex
{
	float3 Position : POSITION;
	float2 Uv : TEXCOORD0;
};

struct LayerCorner
{
	float2 Uv : TEXCOORD0;
	float4 Position : SV_Position;
};

[Attribute( "Clouds" )] Texture2D Clouds;

[shader( "vertex" )]
LayerCorner MainVs( LayerVertex i )
{
	LayerCorner o;
	o.Position = float4( i.Position.xy, 0, 1 );
	o.Uv = i.Uv;
	return o;
}

[TwoSided, NoDepthTest, NoDepthWrite, Blend( BlendMode.Premultiplied )]
[shader( "pixel" )]
float4 MainPs( LayerCorner i ) : SV_Target0
{
	return Clouds.SampleLevel( g_sBilinearClamp, i.Uv, 0 );
}
