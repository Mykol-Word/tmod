using System;
using System.IO;
using System.Numerics;
using Vector = System.Numerics.Vector3;

public sealed record MdlBone( string Name, int Parent, Vector Position, Quaternion Rotation, Vector Angles, Vector PositionScale, Vector AngleScale );

public sealed record MdlAttachment( string Name, int Bone, Matrix4x4 Place );

public readonly record struct MdlVertex( Vector Position, Vector Normal, Vector Tangent, float TangentSide, float U, float V, Vector Weights, int Bone0, int Bone1, int Bone2 );

// the triangles of one choice of a body group that share a material
public sealed class MdlMesh
{
	public int BodyGroup { get; init; }
	public int Choice { get; init; }

	// a column of the skin table, not yet a texture
	public int Material { get; init; }
	public List<MdlVertex> Vertices { get; } = new();
	public List<int> Indices { get; } = new();
}

// a source engine model
public sealed class MdlFile
{
	private const int MAGIC = 0x54534449;
	private const int VERTEX_MAGIC = 0x56534449;
	private const int OLDEST_VERSION = 44;
	private const int NEWEST_VERSION = 49;
	private const int BONE_SIZE = 216;
	private const int TEXTURE_SIZE = 64;
	private const int BODY_PART_SIZE = 16;
	private const int MODEL_SIZE = 148;
	private const int MESH_SIZE = 116;
	private const int ATTACHMENT_SIZE = 92;
	private const int INCLUDE_SIZE = 8;
	private const int POSE_PARAMETER_SIZE = 20;
	private const int FLEX_SIZE = 20;
	private const int HIT_BOX_SET_SIZE = 12;
	private const int HIT_BOX_SIZE = 68;
	private const int FIXUP_SIZE = 12;
	private const int VERTEX_SIZE = 48;
	private const int TANGENT_SIZE = 16;
	private const int MAX_BONES = 256;

	// sizes of the triangle file's structures, which are packed without gaps
	private const int STRIP_BODY_PART_SIZE = 8;
	private const int STRIP_MODEL_SIZE = 8;
	private const int STRIP_LOD_SIZE = 12;
	private const int STRIP_MESH_SIZE = 9;
	private const int STRIP_GROUP_SIZE = 25;

	// newer compilers write two numbers more
	private const int LONG_STRIP_GROUP_SIZE = 33;
	private const int STRIP_VERTEX_SIZE = 9;

	private readonly ByteView file;

	public IReadOnlyList<MdlBone> Bones { get; }
	public IReadOnlyList<MdlAttachment> Attachments { get; }
	public IReadOnlyList<string> Textures { get; }
	public IReadOnlyList<string> TextureFolders { get; }

	// which texture each material uses, for each skin
	public IReadOnlyList<int[]> Skins { get; }

	// other models this one borrows animations from
	public IReadOnlyList<string> Includes { get; }
	public IReadOnlyList<string> BodyGroups { get; }
	public IReadOnlyList<MdlRange> PoseParameters { get; }
	public IReadOnlyList<MdlRange> Flexes { get; }
	public IReadOnlyList<IReadOnlyList<MdlHitBox>> HitBoxSets { get; }
	public string SurfaceProperty { get; }
	public Vector Mins { get; }
	public Vector Maxs { get; }

	// true if the model was made without a skeleton that moves
	public bool IsStatic { get; }
	public ByteView File => file;

	// reads what a model is made of, throwing if it is malformed
	public MdlFile( byte[] contents )
	{
		file = new ByteView( contents );

		if ( file.Int( 0 ) != MAGIC || file.Int( 4 ) is < OLDEST_VERSION or > NEWEST_VERSION )
			throw new InvalidDataException( "not a model this can read" );

		if ( file.Int( 156 ) > MAX_BONES )
			throw new InvalidDataException( "model has too many bones" );

		Mins = file.Vector( 104 );
		Maxs = file.Vector( 116 );
		IsStatic = (file.Int( 152 ) & 0x10) != 0;
		Bones = ReadList( 156, BONE_SIZE, ReadBone );
		Attachments = ReadList( 240, ATTACHMENT_SIZE, ReadAttachment );
		Textures = ReadList( 204, TEXTURE_SIZE, at => CleanPath( file.Text( at + file.Int( at ) ) ) );
		TextureFolders = ReadList( 212, 4, at => CleanPath( file.Text( file.Int( at ) ) ) );
		Includes = ReadList( 336, INCLUDE_SIZE, at => file.Text( at + file.Int( at + 4 ) ) );
		BodyGroups = ReadList( 232, BODY_PART_SIZE, at => file.Text( at + file.Int( at ) ) );
		PoseParameters = ReadList( 300, POSE_PARAMETER_SIZE, at => new MdlRange( file.Text( at + file.Int( at ) ), file.Float( at + 8 ), file.Float( at + 12 ) ) );
		Flexes = ReadList( 268, FLEX_SIZE, at => new MdlRange( file.Text( at + file.Int( at + 4 ) ), file.Float( at + 12 ), file.Float( at + 16 ) ) );
		HitBoxSets = ReadList( 172, HIT_BOX_SET_SIZE, ReadHitBoxes );
		SurfaceProperty = file.Int( 308 ) == 0 ? "" : file.Text( file.Int( 308 ) );
		Skins = ReadSkins();
	}

	// returns how many choices a body group has
	public int CountChoices( int group )
	{
		return file.Count( file.Int( 236 ) + group * BODY_PART_SIZE + 4, MODEL_SIZE );
	}

	// returns the triangles at full detail, or none if the files they are in are not there
	public List<MdlMesh> ReadMeshes( string path, ContentFiles files )
	{
		var start = path[..^".mdl".Length];
		var vertices = files.Read( $"{start}.vvd" );
		var strips = files.Read( $"{start}.dx90.vtx" ) ?? files.Read( $"{start}.dx80.vtx" ) ?? files.Read( $"{start}.vtx" );
		return vertices is null || strips is null ? new() : ReadMeshes( vertices, strips );
	}

	// returns the triangles at full detail, from the files that come with the model
	public List<MdlMesh> ReadMeshes( byte[] vertex_file, byte[] strip_file )
	{
		var vertices = ReadVertices( new ByteView( vertex_file ) );
		var strips = new ByteView( strip_file );
		var meshes = new List<MdlMesh>();

		for ( var part = 0; part < BodyGroups.Count; part++ )
		{
			var body = file.Int( 236 ) + part * BODY_PART_SIZE;
			var strip_body = strips.Int( 32 ) + part * STRIP_BODY_PART_SIZE;
			var choices = file.Count( body + 4, MODEL_SIZE );

			for ( var choice = 0; choice < choices; choice++ )
			{
				var model = body + file.Int( body + 12 ) + choice * MODEL_SIZE;
				var strip_model = strip_body + strips.Int( strip_body + 4 ) + choice * STRIP_MODEL_SIZE;
				var lod = strip_model + strips.Int( strip_model + 4 );
				var first = file.Int( model + 84 ) / VERTEX_SIZE;

				for ( var i = 0; i < file.Count( model + 72, MESH_SIZE ); i++ )
				{
					var source = model + file.Int( model + 76 ) + i * MESH_SIZE;
					var mesh = new MdlMesh { BodyGroup = part, Choice = choice, Material = file.Int( source ) };
					var strip_mesh = lod + strips.Int( lod + 4 ) + i * STRIP_MESH_SIZE;
					AddTriangles( strips, strip_mesh, vertices, first + file.Int( source + 12 ), mesh );

					if ( mesh.Indices.Count > 0 )
						meshes.Add( mesh );
				}
			}
		}

		return meshes;
	}

	// adds the triangles of a mesh with the vertices they use
	private static void AddTriangles( ByteView strips, int source, MdlVertex[] vertices, int first, MdlMesh mesh )
	{
		var groups = source + strips.Int( source + 4 );
		var count = strips.Count( source, STRIP_GROUP_SIZE );

		// a group is never empty, so one that seems to be is still part of the one before
		var size = count > 1 && strips.Int( groups + STRIP_GROUP_SIZE ) == 0 ? LONG_STRIP_GROUP_SIZE : STRIP_GROUP_SIZE;

		for ( var i = 0; i < count; i++ )
		{
			var group = groups + i * size;
			var start = mesh.Vertices.Count;
			var vertex_count = strips.Count( group, STRIP_VERTEX_SIZE );
			var index_count = strips.Count( group + 8, 2 );

			for ( var j = 0; j < vertex_count; j++ )
			{
				var vertex = first + strips.UShort( group + strips.Int( group + 4 ) + j * STRIP_VERTEX_SIZE + 4 );

				if ( vertex < 0 || vertex >= vertices.Length )
					throw new InvalidDataException( $"vertex {vertex} does not exist" );

				mesh.Vertices.Add( vertices[vertex] );
			}

			// source winds triangles clockwise, s&box the other way
			for ( var j = 0; j + 2 < index_count; j += 3 )
			{
				var at = group + strips.Int( group + 12 ) + j * 2;
				mesh.Indices.Add( start + CheckIndex( strips.UShort( at ), vertex_count ) );
				mesh.Indices.Add( start + CheckIndex( strips.UShort( at + 4 ), vertex_count ) );
				mesh.Indices.Add( start + CheckIndex( strips.UShort( at + 2 ), vertex_count ) );
			}
		}
	}

	private static int CheckIndex( int index, int count )
	{
		return index < count ? index : throw new InvalidDataException( $"triangle corner {index} does not exist" );
	}

	// returns every vertex in the order the model's meshes count them
	private static MdlVertex[] ReadVertices( ByteView data )
	{
		if ( data.Int( 0 ) != VERTEX_MAGIC )
			throw new InvalidDataException( "not a model's vertices" );

		var fixups = data.Count( 48, FIXUP_SIZE );
		var start = data.Int( 56 );
		var tangents = data.Int( 60 );

		if ( fixups == 0 )
			return Enumerable.Range( 0, data.Count( 16, VERTEX_SIZE ) ).Select( i => ReadVertex( data, start, tangents, i ) ).ToArray();

		// vertices are stored by detail level, and this puts them back in order
		var vertices = new List<MdlVertex>();

		for ( var i = 0; i < fixups; i++ )
		{
			var fixup = data.Int( 52 ) + i * FIXUP_SIZE;
			var first = data.Int( fixup + 4 );
			var count = data.Count( fixup + 8, VERTEX_SIZE );

			for ( var j = 0; j < count; j++ )
			{
				vertices.Add( ReadVertex( data, start, tangents, first + j ) );
			}

			if ( vertices.Count > data.Length / VERTEX_SIZE )
				throw new InvalidDataException( "model repeats its vertices" );
		}

		return vertices.ToArray();
	}

	private static MdlVertex ReadVertex( ByteView data, int start, int tangents, int index )
	{
		var at = start + index * VERTEX_SIZE;
		var tangent = tangents + index * TANGENT_SIZE;
		var bones = data.Byte( at + 15 );

		return new MdlVertex(
			data.Vector( at + 16 ),
			data.Vector( at + 28 ),
			tangents == 0 ? Vector.UnitX : data.Vector( tangent ),
			tangents == 0 ? 1 : data.Float( tangent + 12 ),
			data.Float( at + 40 ),
			data.Float( at + 44 ),
			new Vector( data.Float( at ), bones > 1 ? data.Float( at + 4 ) : 0, bones > 2 ? data.Float( at + 8 ) : 0 ),
			data.Byte( at + 12 ),
			data.Byte( at + 13 ),
			data.Byte( at + 14 ) );
	}

	private MdlBone ReadBone( int at )
	{
		var parent = file.Int( at + 4 );

		// parents always come first, which also keeps a model from looping
		if ( parent < -1 || parent >= (at - file.Int( 160 )) / BONE_SIZE )
			throw new InvalidDataException( "model has a malformed skeleton" );

		var rotation = new Quaternion( file.Vector( at + 44 ), file.Float( at + 56 ) );
		return new MdlBone( file.Text( at + file.Int( at ) ), parent, file.Vector( at + 32 ), rotation, file.Vector( at + 60 ), file.Vector( at + 72 ), file.Vector( at + 84 ) );
	}

	private MdlAttachment ReadAttachment( int at )
	{
		var row = at + 12;

		// source keeps the axes in columns, this keeps them in rows
		var place = new Matrix4x4(
			file.Float( row ), file.Float( row + 16 ), file.Float( row + 32 ), 0,
			file.Float( row + 4 ), file.Float( row + 20 ), file.Float( row + 36 ), 0,
			file.Float( row + 8 ), file.Float( row + 24 ), file.Float( row + 40 ), 0,
			file.Float( row + 12 ), file.Float( row + 28 ), file.Float( row + 44 ), 1 );

		return new MdlAttachment( file.Text( at + file.Int( at ) ), file.Int( at + 8 ), place );
	}

	private IReadOnlyList<MdlHitBox> ReadHitBoxes( int set )
	{
		var start = set + file.Int( set + 8 );
		return Enumerable.Range( 0, file.Count( set + 4, HIT_BOX_SIZE ) ).Select( i => start + i * HIT_BOX_SIZE ).Select( at => new MdlHitBox( file.Int( at ), file.Int( at + 4 ), file.Vector( at + 8 ), file.Vector( at + 20 ) ) ).ToList();
	}

	private List<int[]> ReadSkins()
	{
		var materials = file.Count( 220, 2 );
		var skins = file.Count( 224, 2 );
		var at = file.Int( 228 );

		if ( (long)materials * skins * 2 > file.Length )
			throw new InvalidDataException( "model has too many skins" );

		return Enumerable.Range( 0, skins ).Select( skin => Enumerable.Range( 0, materials ).Select( i => (int)file.Short( at + (skin * materials + i) * 2 ) ).ToArray() ).ToList();
	}

	// returns the items of a list described by a count and the place it starts
	private List<T> ReadList<T>( int count_at, int size, Func<int, T> read )
	{
		var start = file.Int( count_at + 4 );
		return Enumerable.Range( 0, file.Count( count_at, size ) ).Select( i => read( start + i * size ) ).ToList();
	}

	private static string CleanPath( string path )
	{
		return path.Replace( '\\', '/' ).Trim( '/' ).ToLowerInvariant();
	}
}
