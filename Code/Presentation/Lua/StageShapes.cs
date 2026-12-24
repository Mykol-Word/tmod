// draws the triangles lua made in a frame
public sealed class StageShapes : SceneCustomObject
{
	private readonly List<(Material Material, Vertex[] Corners)> batches = new();

	public StageShapes( SceneWorld world ) : base( world )
	{
	}

	public void Reset()
	{
		batches.Clear();
	}

	public void Add( Material material, Vertex[] corners )
	{
		batches.Add( (material, corners) );
	}

	public override void RenderSceneObject()
	{
		foreach ( var (material, corners) in batches )
		{
			Graphics.Draw( corners, corners.Length, material );
		}
	}
}
