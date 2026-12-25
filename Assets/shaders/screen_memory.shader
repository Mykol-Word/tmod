// mixes the picture into what is remembered of the last ones
import sbox.post.v1;

[Blend( BlendMode.Alpha )]
public struct ScreenMemory : IPostProcess
{
	float Share = 1;

	public float4 Shade( PostInput i )
	{
		return float4( i.SceneColor( i.Uv ), Share );
	}
}
