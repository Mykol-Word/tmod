// flat shapes lua draws in the world on top of everything there, otherwise the same as lua_shape
import sbox.pass.v1;

struct ShapeVertex
{
	float3 vPositionWs : POSITION;
	float4 vColor : COLOR0;
	float4 vUv : TEXCOORD0;
};

struct ShapeVaryings
{
	float4 vColor : TEXCOORD0;
	float2 vUv : TEXCOORD1;
	float4 vPosition : SV_Position;
};

[Srgb] Texture2D ShapeImage;
float ShapeCovers;

// where a shape that was kept is put, as what is left of a matrix without its last column
[Attribute( "ShapeX" )] float4 g_vShapeX = float4( 1, 0, 0, 0 );
[Attribute( "ShapeY" )] float4 g_vShapeY = float4( 0, 1, 0, 0 );
[Attribute( "ShapeZ" )] float4 g_vShapeZ = float4( 0, 0, 1, 0 );

[Sampler( Filter.Anisotropic, Address.Wrap )] SamplerState g_ShapeSampler;

[shader( "vertex" )]
ShapeVaryings MainVs( ShapeVertex i )
{
	ShapeVaryings o;
	o.vColor = float4( SrgbGammaToLinear( i.vColor.rgb ), i.vColor.a );
	o.vUv = i.vUv.xy;
	float4 place = float4( i.vPositionWs, 1 );
	o.vPosition = Position3WsToPs( float3( dot( g_vShapeX, place ), dot( g_vShapeY, place ), dot( g_vShapeZ, place ) ) );
	return o;
}

// what is added to the world covers nothing of it
[Blend( BlendMode.Premultiplied ), NoDepthWrite, NoDepthTest, TwoSided]
[shader( "pixel" )]
float4 MainPs( ShapeVaryings i ) : SV_Target0
{
	float4 color = ShapeImage.Sample( g_ShapeSampler, i.vUv ) * i.vColor;
	return float4( color.rgb * color.a, color.a * ShapeCovers );
}
