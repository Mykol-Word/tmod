// draws the triangles lua made in a frame
public sealed class StageShapes : SceneCustomObject
{
	// triangles that follow each other in one material, which are drawn at once
	private sealed class Batch
	{
		public Material Material { get; set; }
		public RenderAttributes Attributes { get; set; }
		public List<Vertex> Corners { get; } = new();
	}

	private readonly List<Batch> batches = new();
	private readonly RenderAttributes frame = new();
	private int used;

	// whether the shapes are given a picture of what is behind them
	public bool SeesFrame { get; init; }

	public StageShapes( SceneWorld world ) : base( world )
	{
	}

	public void Reset()
	{
		used = 0;
	}

	public void Add( Material material, StageCorner[] corners, RenderAttributes attributes = null )
	{
		if ( used == 0 || batches[used - 1].Material != material || batches[used - 1].Attributes != attributes )
			Begin( material, attributes );

		foreach ( var corner in corners )
		{
			var colour = new Color32( corner.Colour.Red, corner.Colour.Green, corner.Colour.Blue, corner.Colour.Alpha );
			var others = new Vector4( corner.Next.U, corner.Next.V, corner.Second.U, corner.Second.V );
			batches[used - 1].Corners.Add( new Vertex( corner.Position, new Vector4( corner.U, corner.V, 0, 0 ), colour ) { Normal = new Vector3( corner.Blend, 0, 1 ), Tangent = others } );
		}
	}

	public override void RenderSceneObject()
	{
		if ( SeesFrame && used > 0 )
			Graphics.GrabFrameTexture( "SeenFrame", frame );

		for ( var i = 0; i < used; i++ )
		{
			Graphics.Draw( batches[i].Corners, batches[i].Corners.Count, batches[i].Material, SeesFrame ? frame : batches[i].Attributes );
		}
	}

	// starts the next batch, in the room one from an earlier frame left
	private void Begin( Material material, RenderAttributes attributes )
	{
		if ( used == batches.Count )
			batches.Add( new Batch() );

		batches[used].Material = material;
		batches[used].Attributes = attributes;
		batches[used++].Corners.Clear();
	}
}
