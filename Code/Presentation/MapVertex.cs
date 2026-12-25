using System.Runtime.InteropServices;

// a map's vertex, whose colour holds how much of a terrain's second layer shows
[StructLayout( LayoutKind.Sequential )]
public struct MapVertex
{
	[VertexLayout.Position]
	public Vector3 position;

	[VertexLayout.Normal]
	public Vector3 normal;

	[VertexLayout.Tangent]
	public Vector4 tangent;

	[VertexLayout.TexCoord]
	public Vector2 texcoord;

	[VertexLayout.Color]
	public Color32 blend;

	// where its light is, in squares of the map's light sheet
	[VertexLayout.TexCoord( 3 )]
	public Vector2 light;

	public MapVertex( BspVertex source )
	{
		position = source.Position;
		normal = source.Normal;
		tangent = new Vector4( source.Tangent, source.TangentSide );
		texcoord = new Vector2( source.U, source.V );
		blend = Color.White.WithAlpha( source.Blend );
		light = new Vector2( source.LightU, source.LightV );
	}
}
