// triangles in the order they are drawn, where those that follow each other in one material are drawn at once
public sealed class StageBatches
{
	private sealed class Batch
	{
		public Material Material { get; set; }
		public RenderAttributes Attributes { get; set; }
		public List<Vertex> Corners { get; } = new();
	}

	private readonly List<Batch> batches = new();
	private int used;

	public bool IsEmpty => used == 0;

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

	// draws everything, with the same attributes if some are given and each batch's own otherwise
	public void Draw( RenderAttributes shared = null )
	{
		for ( var i = 0; i < used; i++ )
		{
			Graphics.Draw( batches[i].Corners, batches[i].Corners.Count, batches[i].Material, shared ?? batches[i].Attributes );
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
