using System;
using System.Numerics;

// draws the triangles lua made in a frame
public sealed class StageShapes : SceneCustomObject
{
	private readonly StageBatches batches = new();
	private readonly RenderAttributes frame = new();

	// whether the shapes are given a picture of what is behind them
	public bool SeesFrame { get; init; }

	public StageShapes( SceneWorld world ) : base( world )
	{
	}

	public void Reset()
	{
		batches.Reset();
	}

	public void Add( Material material, ReadOnlySpan<StageCorner> corners, RenderAttributes attributes = null )
	{
		batches.Add( material, corners, attributes );
	}

	public void Add( Material material, GpuBuffer<Vertex> corners, in Matrix4x4 place, RenderAttributes attributes = null )
	{
		batches.Add( material, corners, place, attributes );
	}

	public override void RenderSceneObject()
	{
		if ( SeesFrame && !batches.IsEmpty )
			Graphics.GrabFrameTexture( "SeenFrame", frame );

		batches.Draw( SeesFrame ? frame : null );
	}
}
