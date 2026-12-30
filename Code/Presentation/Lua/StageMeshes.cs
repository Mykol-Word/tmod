// keeps shapes lua draws again and again on the graphics card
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

	private readonly Dictionary<LuaMesh, Kept> known = new();
	private int frame;

	// returns the corners of a shape before they are put anywhere, or null for one that was not drawn before
	public GpuBuffer<Vertex> Find( LuaMesh mesh )
	{
		if ( mesh.Corners.Length < LEAST_CORNERS )
			return null;

		if ( !known.TryGetValue( mesh, out var kept ) || kept.Corners != mesh.Corners )
		{
			kept?.Buffer?.Dispose();
			known.Remove( mesh );

			if ( known.Count < MOST_KEPT )
				known[mesh] = new Kept { Corners = mesh.Corners, Frame = frame };

			return null;
		}

		// scripts make some shapes anew for every frame, so only what is drawn twice is worth keeping
		kept.Buffer ??= Make( mesh.Corners );
		kept.Frame = frame;
		return kept.Buffer;
	}

	// ends a frame, letting go of what is not drawn any more
	public void Finish()
	{
		frame++;

		foreach ( var (mesh, kept) in known )
		{
			if ( frame - kept.Frame <= KEPT_FRAMES )
				continue;

			kept.Buffer?.Dispose();
			known.Remove( mesh );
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

	private static GpuBuffer<Vertex> Make( StageCorner[] corners )
	{
		var buffer = new GpuBuffer<Vertex>( corners.Length, GpuBuffer.UsageFlags.Vertex );
		buffer.SetData( corners.Select( corner => StageBatches.ToVertex( corner ) ).ToArray() );
		return buffer;
	}
}
