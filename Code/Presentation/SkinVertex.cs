using System.Runtime.InteropServices;

// a model's vertex, held by up to three bones
[StructLayout( LayoutKind.Sequential )]
public struct SkinVertex
{
	[VertexLayout.Position]
	public Vector3 position;

	[VertexLayout.Normal]
	public Vector3 normal;

	[VertexLayout.Tangent]
	public Vector4 tangent;

	[VertexLayout.TexCoord]
	public Vector2 texcoord;

	[VertexLayout.BlendIndices]
	public Color32 bones;

	[VertexLayout.BlendWeight]
	public Color32 weights;

	public SkinVertex( MdlVertex source )
	{
		position = source.Position;
		normal = source.Normal;
		tangent = new Vector4( source.Tangent, source.TangentSide );
		texcoord = new Vector2( source.U, source.V );
		bones = new Color32( (byte)source.Bone0, (byte)source.Bone1, (byte)source.Bone2, 0 );

		// the first takes what rounding leaves over
		var second = (byte)(source.Weights.Y * byte.MaxValue);
		var third = (byte)(source.Weights.Z * byte.MaxValue);
		weights = new Color32( (byte)(byte.MaxValue - second - third), second, third, 0 );
	}

	public SkinVertex( SimpleVertex source, int bone )
	{
		position = source.position;
		normal = source.normal;
		tangent = new Vector4( source.tangent, 1 );
		texcoord = source.texcoord;
		bones = new Color32( (byte)bone, 0, 0, 0 );
		weights = new Color32( byte.MaxValue, 0, 0, 0 );
	}
}
