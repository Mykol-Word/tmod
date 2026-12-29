using System;

// triangles in the order they are drawn, where those that follow each other in one material are drawn at once
public sealed class StageBatches
{
	private sealed class Batch
	{
		public Material Material { get; set; }
		public RenderAttributes Attributes { get; set; }
		public List<Vertex> Corners { get; } = new();

		// corners that are on the graphics card already, or null
		public GpuBuffer<Vertex> Kept { get; set; }
	}

	private readonly List<Batch> batches = new();
	private int used;

	public bool IsEmpty => used == 0;

	public void Reset()
	{
		used = 0;
	}

	public void Add( Material material, ReadOnlySpan<StageCorner> corners, RenderAttributes attributes = null )
	{
		if ( used == 0 || batches[used - 1].Kept is not null || batches[used - 1].Material != material || batches[used - 1].Attributes != attributes )
			Begin( material, attributes );

		var target = batches[used - 1].Corners;
		target.EnsureCapacity( target.Count + corners.Length );

		foreach ( ref readonly var corner in corners )
		{
			target.Add( ToVertex( corner ) );
		}
	}

	public void Add( Material material, GpuBuffer<Vertex> corners, RenderAttributes attributes = null )
	{
		Begin( material, attributes );
		batches[used - 1].Kept = corners;
	}

	// returns a corner the way the graphics card gets it
	public static Vertex ToVertex( in StageCorner corner )
	{
		var colour = new Color32( corner.Colour.Red, corner.Colour.Green, corner.Colour.Blue, corner.Colour.Alpha );
		var others = new Vector4( corner.Next.U, corner.Next.V, corner.Second.U, corner.Second.V );
		return new Vertex( corner.Position, new Vector4( corner.U, corner.V, 0, 0 ), colour ) { Normal = new Vector3( corner.Blend, 0, 1 ), Tangent = others };
	}

	// draws everything, with the same attributes if some are given and each batch's own otherwise
	public void Draw( RenderAttributes shared = null )
	{
		for ( var i = 0; i < used; i++ )
		{
			var batch = batches[i];

			if ( batch.Kept is { } kept )
				Graphics.Draw( kept, batch.Material, 0, 0, shared ?? batch.Attributes );
			else
				Graphics.Draw( batch.Corners, batch.Corners.Count, batch.Material, shared ?? batch.Attributes );
		}
	}

	// starts the next batch, in the room one from an earlier frame left
	private void Begin( Material material, RenderAttributes attributes )
	{
		if ( used == batches.Count )
			batches.Add( new Batch() );

		batches[used].Material = material;
		batches[used].Attributes = attributes;
		batches[used].Kept = null;
		batches[used++].Corners.Clear();
	}
}
