using System;
using System.IO;
using System.Text;
using Vector = System.Numerics.Vector3;

// one piece of a model that collides, made of convex shapes
public sealed record PhySolid( List<PhyHull> Hulls );

// a convex shape, given by its corners and which three make each triangle
public sealed record PhyHull( List<Vector> Corners, List<int> Triangles );

// the collision shapes that come with a source engine model or map
public sealed class PhyFile
{
	private const int MAGIC = 0x59485056;
	private const int SURFACE_HEADER = 28;
	private const int SURFACE_SIZE = 48;
	private const int NODE_SIZE = 28;
	private const int LEDGE_SIZE = 16;
	private const int TRIANGLE_SIZE = 16;
	private const int POINT_SIZE = 16;
	private const int MAX_NODES = 65536;
	private const float INCHES = 1 / 0.0254f;

	public List<PhySolid> Solids { get; } = new();

	// masses, materials and joints
	public KeyValues Settings { get; }

	// reads a .phy file, throwing if it is malformed
	public PhyFile( byte[] contents )
	{
		var file = new ByteView( contents );
		var count = file.Count( 8, SURFACE_HEADER );
		var at = file.Int( 0 );

		for ( var i = 0; i < count; i++ )
		{
			var size = file.Int( at );
			file.Slice( at, size );
			Solids.Add( ReadSolid( file, at + 4, size ) );
			at += 4 + size;
		}

		Settings = KeyValues.Parse( Encoding.UTF8.GetString( file.Slice( at, file.Length - at ) ) );
	}

	// reads one solid, which maps also use for their moving parts
	public static PhySolid ReadSolid( ByteView file, int at, int size )
	{
		var hulls = new List<PhyHull>();
		file.Slice( at, size );

		// the oldest models leave out the header, and a few use a height map
		var has_header = file.Int( at ) == MAGIC;

		if ( has_header && file.Short( at + 6 ) != 0 )
			return new PhySolid( hulls );

		var surface = has_header ? at + SURFACE_HEADER : at;
		var nodes = new Stack<int>();
		nodes.Push( surface + file.Int( surface + 32 ) );

		for ( var visited = 0; nodes.TryPop( out var node ); visited++ )
		{
			if ( visited > MAX_NODES )
				throw new InvalidDataException( "collision shape is not a tree" );

			var right = file.Int( node );

			if ( right == 0 )
			{
				hulls.Add( ReadHull( file, node + file.Int( node + 4 ) ) );
				continue;
			}

			nodes.Push( node + right );
			nodes.Push( node + NODE_SIZE );
		}

		return new PhySolid( hulls );
	}

	private static PhyHull ReadHull( ByteView file, int ledge )
	{
		var points = ledge + file.Int( ledge );
		var triangles = Math.Max( 0, (int)file.Short( ledge + 12 ) );
		var used = new List<int>();
		var corners = new List<int>();

		for ( var i = 0; i < triangles * 3; i++ )
		{
			var point = file.UShort( ledge + LEDGE_SIZE + i / 3 * TRIANGLE_SIZE + 4 + i % 3 * 4 );
			var corner = used.IndexOf( point );

			if ( corner < 0 )
			{
				corner = used.Count;
				used.Add( point );
			}

			corners.Add( corner );
		}

		return new PhyHull( used.Select( index => ReadPoint( file, points + index * POINT_SIZE ) ).ToList(), corners );
	}

	// returns a point turned from the physics engine's metres and axes to source's
	private static Vector ReadPoint( ByteView file, int at )
	{
		var point = file.Vector( at ) * INCHES;
		return new Vector( point.X, point.Z, -point.Y );
	}
}
