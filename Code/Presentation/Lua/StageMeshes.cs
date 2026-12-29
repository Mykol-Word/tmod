using System.Numerics;

// keeps shapes lua draws in the same place all the time on the graphics card
public sealed class StageMeshes
{
	// what has fewer corners is as quick to send each time
	private const int LEAST_CORNERS = 90;
	private const int MOST_KEPT = 1024;

	// how many frames something is kept for without being drawn
	private const int KEPT_FRAMES = 120;

	private sealed class Kept
	{
		public StageCorner[] Corners { get; init; }
		public GpuBuffer<Vertex> Buffer { get; set; }
		public int Frame { get; set; }
	}

	private readonly Dictionary<(LuaMesh Mesh, Matrix4x4 Transform), Kept> known = new();
	private int frame;

	// returns the corners of a shape where it is drawn, or null for one that was not there lately
	public GpuBuffer<Vertex> Find( LuaMesh mesh, in Matrix4x4 transform )
	{
		if ( mesh.Corners.Length < LEAST_CORNERS )
			return null;

		var key = (mesh, transform);

		if ( !known.TryGetValue( key, out var kept ) || kept.Corners != mesh.Corners )
		{
			kept?.Buffer?.Dispose();
			known.Remove( key );

			if ( known.Count < MOST_KEPT )
				known[key] = new Kept { Corners = mesh.Corners, Frame = frame };

			return null;
		}

		// what moves is somewhere else in every frame, so only what stays is worth keeping
		if ( kept.Buffer is null && kept.Frame == frame - 1 )
			kept.Buffer = Make( mesh.Corners, transform );

		kept.Frame = frame;
		return kept.Buffer;
	}

	// ends a frame, letting go of what is not drawn any more
	public void Finish()
	{
		frame++;

		foreach ( var (key, kept) in known )
		{
			if ( frame - kept.Frame <= (kept.Buffer is null ? 1 : KEPT_FRAMES) )
				continue;

			kept.Buffer?.Dispose();
			known.Remove( key );
		}
	}

	public void Delete()
	{
		foreach ( var kept in known.Values )
		{
			kept.Buffer?.Dispose();
		}

		known.Clear();
	}

	private static GpuBuffer<Vertex> Make( StageCorner[] corners, Matrix4x4 transform )
	{
		var buffer = new GpuBuffer<Vertex>( corners.Length, GpuBuffer.UsageFlags.Vertex );
		buffer.SetData( corners.Select( corner => StageBatches.ToVertex( corner with { Position = System.Numerics.Vector3.Transform( corner.Position, transform ) } ) ).ToArray() );
		return buffer;
	}
}
