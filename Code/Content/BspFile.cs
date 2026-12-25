using System;
using System.IO;
using System.Text;
using Vector = System.Numerics.Vector3;

// a compiled source engine map
public sealed class BspFile
{
	private const int MAGIC = 0x50534256;
	private const int LZMA_MAGIC = 0x414d5a4c;
	private const int LZMA_HEADER = 17;
	private const int LUMP_ENTRY = 16;
	private const int ENTITIES = 0;
	private const int PLANES = 1;
	private const int TEXTURE_DATA = 2;
	private const int VERTICES = 3;
	private const int NODES = 5;
	private const int TEXTURE_INFO = 6;
	private const int FACES = 7;
	private const int LEAVES = 10;
	private const int EDGES = 12;
	private const int LEAF_BRUSHES = 17;
	private const int BRUSHES = 18;
	private const int BRUSH_SIDES = 19;
	private const int SURFACE_EDGES = 13;
	private const int MODELS = 14;
	private const int DISPLACEMENTS = 26;
	private const int DISPLACEMENT_VERTICES = 33;
	private const int GAME_LUMPS = 35;
	private const int PAK_FILE = 40;
	private const int TEXTURE_NAMES = 43;
	private const int TEXTURE_NAME_OFFSETS = 44;
	private const int FACES_HDR = 58;

	private const int PLANE_SIZE = 20;
	private const int TEXTURE_DATA_SIZE = 32;
	private const int VECTOR_SIZE = 12;
	private const int TEXTURE_INFO_SIZE = 72;
	private const int FACE_SIZE = 56;
	private const int NODE_SIZE = 32;
	private const int LEAF_SIZE = 32;
	private const int OLD_LEAF_SIZE = 56;
	private const int AREA_MASK = 0x1ff;
	private const int NO_AREA = -1;
	private const float DEFAULT_SKY_SCALE = 16;
	private const int MODEL_SIZE = 48;
	private const int GAME_LUMP_SIZE = 16;
	private const int STATIC_PROPS = 0x73707270;
	private const float MOST_BLEND = 255f;
	private const int DISPLACEMENT_SIZE = 176;
	private const int DISPLACEMENT_VERTEX_SIZE = 20;
	private const int MIN_POWER = 2;
	private const int MAX_POWER = 4;

	// sky, triggers, nodraw, hint and skip surfaces, which are never drawn
	private const int INVISIBLE_FLAGS = 0x2 | 0x4 | 0x40 | 0x80 | 0x100 | 0x200;

	private readonly byte[] file;
	private readonly byte[] planes;
	private readonly byte[] vertices;
	private readonly byte[] edges;
	private readonly byte[] surface_edges;
	private readonly byte[] faces;
	private readonly byte[] texture_info;
	private readonly byte[] models;
	private readonly byte[] displacements;
	private readonly byte[] displacement_vertices;
	private readonly byte[] nodes;
	private readonly byte[] leaves;
	private readonly int leaf_size;
	private readonly int sky_area = NO_AREA;
	private readonly List<BspMaterial> materials;

	public IReadOnlyList<BspEntity> Entities { get; }
	public IReadOnlyList<BspStaticProp> StaticProps { get; }
	public int ModelCount => models.Length / MODEL_SIZE;

	// where the miniature room drawn as a distant skybox is seen from, or null if there is none
	public BspSky Sky { get; }

	// reads a map, throwing if it is malformed
	public BspFile( byte[] file )
	{
		this.file = file;

		if ( file.Length < 8 || BitConverter.ToInt32( file ) != MAGIC )
			throw new InvalidDataException( "not a source engine map" );

		planes = ReadLump( PLANES );
		vertices = ReadLump( VERTICES );
		edges = ReadLump( EDGES );
		surface_edges = ReadLump( SURFACE_EDGES );
		faces = ReadLump( FACES );
		texture_info = ReadLump( TEXTURE_INFO );
		models = ReadLump( MODELS );
		nodes = ReadLump( NODES );
		leaves = ReadLump( LEAVES );
		leaf_size = BitConverter.ToInt32( file, 8 + LEAVES * LUMP_ENTRY + 8 ) == 0 ? OLD_LEAF_SIZE : LEAF_SIZE;
		displacements = ReadLump( DISPLACEMENTS );
		displacement_vertices = ReadLump( DISPLACEMENT_VERTICES );
		materials = ReadMaterials();
		Entities = BspEntity.ParseAll( Encoding.UTF8.GetString( ReadLump( ENTITIES ) ) );

		StaticProps = BspStaticProp.ReadAll( ReadGameLump( STATIC_PROPS ) );

		// maps lit only for hdr keep their faces elsewhere
		if ( faces.Length == 0 )
			faces = ReadLump( FACES_HDR );

		if ( Entities.FirstOrDefault( entity => entity.ClassName == "sky_camera" ) is { } sky )
		{
			sky_area = FindArea( sky.Origin );
			Sky = new BspSky( sky.Origin, sky.GetNumbers( "scale" ).FirstOrDefault( DEFAULT_SKY_SCALE ) );
		}
	}

	// returns the files packed into the map
	public PakFile OpenPak()
	{
		return new PakFile( ReadLump( PAK_FILE ) );
	}

	// returns what of the map stops players
	public BspCollision MakeCollision()
	{
		return new BspCollision( planes, nodes, leaves, leaf_size, ReadLump( LEAF_BRUSHES ), ReadLump( BRUSHES ), ReadLump( BRUSH_SIDES ), models, GetTerrain(), ReadCovers() );
	}

	// returns the corners of every triangle of each piece of terrain, and the number of what covers it
	private IEnumerable<(Vector[] Corners, int Surface)> GetTerrain()
	{
		for ( var face = 0; face + FACE_SIZE <= faces.Length; face += FACE_SIZE )
		{
			var displacement = BitConverter.ToInt16( faces, face + 12 );

			if ( displacement < 0 )
				continue;

			var (_, raised, _, size) = ReadGrid( displacement * DISPLACEMENT_SIZE, ReadCorners( face ) );
			yield return (GetTriangles( size ).Select( corner => raised[corner] ).ToArray(), BitConverter.ToInt16( faces, face + 10 ));
		}
	}

	// returns what covers surfaces, by the numbers they have for it
	private List<BspCover> ReadCovers()
	{
		var covers = new List<BspCover>();

		for ( var i = 0; i + TEXTURE_INFO_SIZE <= texture_info.Length; i += TEXTURE_INFO_SIZE )
		{
			covers.Add( new BspCover( materials.ElementAtOrDefault( BitConverter.ToInt32( texture_info, i + 68 ) )?.Name ?? "", BitConverter.ToInt32( texture_info, i + 64 ) ) );
		}

		return covers;
	}

	// returns true if a point is in the miniature room drawn as a distant skybox
	public bool IsInSky( Vector point )
	{
		return sky_area != NO_AREA && FindArea( point ) == sky_area;
	}

	// returns the visible surfaces of a model that are in the skybox room or outside it, where model 0 is the world and the rest belong to entities
	public List<BspSurface> GetSurfaces( int model, bool in_sky = false )
	{
		var surfaces = new Dictionary<BspMaterial, BspSurface>();
		var first = BitConverter.ToInt32( models, model * MODEL_SIZE + 40 );
		var count = BitConverter.ToInt32( models, model * MODEL_SIZE + 44 );

		for ( var i = first; i < first + count; i++ )
		{
			AddFace( i * FACE_SIZE, surfaces, in_sky );
		}

		return surfaces.Values.ToList();
	}

	// adds one face to the surface of its material, unless it is on the other side of the skybox
	private void AddFace( int face, Dictionary<BspMaterial, BspSurface> surfaces, bool in_sky )
	{
		var info = BitConverter.ToInt16( faces, face + 10 ) * TEXTURE_INFO_SIZE;

		if ( info < 0 || (BitConverter.ToInt32( texture_info, info + 64 ) & INVISIBLE_FLAGS) != 0 )
			return;

		var corners = ReadCorners( face );
		var normal = ReadVector( planes, BitConverter.ToUInt16( faces, face ) * PLANE_SIZE );
		var middle = corners.Aggregate( Vector.Zero, ( sum, corner ) => sum + corner ) / Math.Max( 1, corners.Length );

		if ( IsInSky( middle + normal ) != in_sky )
			return;

		var material = materials[BitConverter.ToInt32( texture_info, info + 68 )];

		if ( !surfaces.TryGetValue( material, out var surface ) )
			surfaces[material] = surface = new BspSurface { Material = material };

		var displacement = BitConverter.ToInt16( faces, face + 12 );

		if ( displacement >= 0 )
		{
			AddDisplacement( displacement * DISPLACEMENT_SIZE, info, corners, normal, surface );
			return;
		}

		var start = surface.Vertices.Count;

		foreach ( var corner in corners )
		{
			surface.Vertices.Add( MakeVertex( corner, corner, normal, info, material, 0 ) );
		}

		// source winds faces clockwise, s&box the other way
		for ( var i = 2; i < corners.Length; i++ )
		{
			surface.Indices.Add( start );
			surface.Indices.Add( start + i );
			surface.Indices.Add( start + i - 1 );
		}
	}

	// returns the number of the sealed off part of the map a point is in
	private int FindArea( Vector point )
	{
		var node = 0;

		// a well formed tree is never deeper than its node count
		for ( var i = 0; i <= nodes.Length / NODE_SIZE; i++ )
		{
			if ( node < 0 )
				return BitConverter.ToInt16( leaves, (-1 - node) * leaf_size + 6 ) & AREA_MASK;

			var plane = BitConverter.ToInt32( nodes, node * NODE_SIZE ) * PLANE_SIZE;
			var is_behind = Vector.Dot( point, ReadVector( planes, plane ) ) < BitConverter.ToSingle( planes, plane + 12 );
			node = BitConverter.ToInt32( nodes, node * NODE_SIZE + (is_behind ? 8 : 4) );
		}

		throw new InvalidDataException( "malformed map tree" );
	}

	// adds the terrain grid that replaces a four sided face
	private void AddDisplacement( int displacement, int info, Vector[] corners, Vector face_normal, BspSurface surface )
	{
		var (flat, raised, blends, size) = ReadGrid( displacement, corners );
		var start = surface.Vertices.Count;

		for ( var i = 0; i < flat.Length; i++ )
		{
			surface.Vertices.Add( MakeVertex( raised[i], flat[i], GridNormal( raised, size, i, face_normal ), info, surface.Material, blends[i] ) );
		}

		surface.Indices.AddRange( GetTriangles( size ).Select( corner => start + corner ) );
	}

	// returns the corners of a grid's triangles
	private static IEnumerable<int> GetTriangles( int size )
	{
		for ( var i = 0; i < (size - 1) * (size - 1); i++ )
		{
			var corner = i / (size - 1) * size + i % (size - 1);

			// the diagonal turns with every cell
			int[] offsets = corner % 2 == 1 ? [0, 1, size, 1, size + 1, size] : [0, 1, size + 1, 0, size + 1, size];

			foreach ( var offset in offsets )
			{
				yield return corner + offset;
			}
		}
	}

	// returns a terrain grid before and after it is raised, and how much of its second layer shows
	private (Vector[] Flat, Vector[] Raised, float[] Blends, int Size) ReadGrid( int displacement, Vector[] corners )
	{
		var power = BitConverter.ToInt32( displacements, displacement + 20 );

		if ( power < MIN_POWER || power > MAX_POWER || corners.Length != 4 )
			throw new InvalidDataException( "malformed displacement" );

		var origin = ReadVector( displacements, displacement );
		var first = BitConverter.ToInt32( displacements, displacement + 12 );
		var turn = Enumerable.Range( 0, 4 ).MinBy( i => Vector.DistanceSquared( corners[i], origin ) );
		var size = (1 << power) + 1;
		var flat = new Vector[size * size];
		var raised = new Vector[size * size];
		var blends = new float[size * size];

		for ( var i = 0; i < flat.Length; i++ )
		{
			var along = i / size / (size - 1f);
			var across = i % size / (size - 1f);
			var left = Vector.Lerp( corners[turn], corners[(turn + 1) % 4], along );
			var right = Vector.Lerp( corners[(turn + 3) % 4], corners[(turn + 2) % 4], along );
			var offset = (first + i) * DISPLACEMENT_VERTEX_SIZE;
			flat[i] = Vector.Lerp( left, right, across );
			raised[i] = flat[i] + ReadVector( displacement_vertices, offset ) * BitConverter.ToSingle( displacement_vertices, offset + 12 );
			blends[i] = BitConverter.ToSingle( displacement_vertices, offset + 16 ) / MOST_BLEND;
		}

		return (flat, raised, blends, size);
	}

	// returns the direction a grid point faces, on the same side as the face it came from
	private static Vector GridNormal( Vector[] grid, int size, int index, Vector face_normal )
	{
		var row = index / size;
		var column = index % size;
		var along = grid[Math.Min( row + 1, size - 1 ) * size + column] - grid[Math.Max( row - 1, 0 ) * size + column];
		var across = grid[row * size + Math.Min( column + 1, size - 1 )] - grid[row * size + Math.Max( column - 1, 0 )];
		var normal = Vector.Cross( across, along );

		if ( normal.LengthSquared() < 0.0001f )
			return face_normal;

		normal = Vector.Normalize( normal );
		return Vector.Dot( normal, face_normal ) < 0 ? -normal : normal;
	}

	// returns a vertex textured from where it was before any displacement
	private BspVertex MakeVertex( Vector position, Vector flat, Vector normal, int info, BspMaterial material, float blend )
	{
		var across = ReadVector( texture_info, info );
		var down = ReadVector( texture_info, info + 16 );
		var u = Vector.Dot( flat, across ) + BitConverter.ToSingle( texture_info, info + 12 );
		var v = Vector.Dot( flat, down ) + BitConverter.ToSingle( texture_info, info + 28 );
		var tangent = across.LengthSquared() > 0 ? Vector.Normalize( across ) : Vector.UnitX;
		var side = Vector.Dot( Vector.Cross( normal, tangent ), down ) < 0 ? 1 : -1;
		return new BspVertex( position, normal, tangent, side, u / material.Width, v / material.Height, blend );
	}

	// returns the outline of a face
	private Vector[] ReadCorners( int face )
	{
		var first = BitConverter.ToInt32( faces, face + 4 );
		var corners = new Vector[Math.Max( 0, (int)BitConverter.ToInt16( faces, face + 8 ) )];

		for ( var i = 0; i < corners.Length; i++ )
		{
			// a negative edge is walked from its second vertex
			var edge = BitConverter.ToInt32( surface_edges, (first + i) * 4 );
			var vertex = BitConverter.ToUInt16( edges, edge >= 0 ? edge * 4 : -edge * 4 + 2 );
			corners[i] = ReadVector( vertices, vertex * VECTOR_SIZE );
		}

		return corners;
	}

	// returns every material the map uses
	private List<BspMaterial> ReadMaterials()
	{
		var data = ReadLump( TEXTURE_DATA );
		var names = ReadLump( TEXTURE_NAMES );
		var offsets = ReadLump( TEXTURE_NAME_OFFSETS );
		var found = new List<BspMaterial>();

		for ( var i = 0; i + TEXTURE_DATA_SIZE <= data.Length; i += TEXTURE_DATA_SIZE )
		{
			var name = names.AsSpan( BitConverter.ToInt32( offsets, BitConverter.ToInt32( data, i + 12 ) * 4 ) );
			var width = Math.Max( 1, BitConverter.ToInt32( data, i + 16 ) );
			var height = Math.Max( 1, BitConverter.ToInt32( data, i + 20 ) );
			var text = Encoding.UTF8.GetString( name.Slice( 0, name.IndexOf( (byte)0 ) ) ).ToLowerInvariant();
			found.Add( new BspMaterial( text, ReadVector( data, i ), width, height ) );
		}

		return found;
	}

	// returns a section of the file, unpacked if it is compressed
	private byte[] ReadLump( int index )
	{
		var entry = 8 + index * LUMP_ENTRY;
		return Unpack( file.AsSpan( BitConverter.ToInt32( file, entry ), BitConverter.ToInt32( file, entry + 4 ) ) );
	}

	// returns a section that belongs to the game rather than the engine, or nothing if the map has none
	private byte[] ReadGameLump( int id )
	{
		var view = new ByteView( file );
		var list = view.Int( 8 + GAME_LUMPS * LUMP_ENTRY );

		if ( view.Int( 8 + GAME_LUMPS * LUMP_ENTRY + 4 ) < 4 )
			return [];

		for ( var i = 0; i < view.Count( list, GAME_LUMP_SIZE ); i++ )
		{
			var entry = list + 4 + i * GAME_LUMP_SIZE;

			if ( view.Int( entry ) != id )
				continue;

			// a packed section gives the size it unpacks to, and ends where the next one starts
			var start = view.Int( entry + 8 );
			var is_packed = (view.UShort( entry + 4 ) & 1) != 0;
			return Unpack( view.Slice( start, is_packed ? view.Int( entry + GAME_LUMP_SIZE + 8 ) - start : view.Int( entry + 12 ) ) );
		}

		return [];
	}

	// returns a section's contents, which may be compressed
	private static byte[] Unpack( ReadOnlySpan<byte> lump )
	{
		if ( lump.Length < LZMA_HEADER || BitConverter.ToInt32( lump ) != LZMA_MAGIC )
			return lump.ToArray();

		// the engine stores the same fields as an .lzma file in another order
		var size = BitConverter.GetBytes( (ulong)BitConverter.ToUInt32( lump.Slice( 4 ) ) );
		return Lzma.Decompress( [.. lump.Slice( 12, 5 ), .. size, .. lump.Slice( LZMA_HEADER )] );
	}

	// returns three floats
	private static Vector ReadVector( byte[] data, int offset )
	{
		return new Vector( BitConverter.ToSingle( data, offset ), BitConverter.ToSingle( data, offset + 4 ), BitConverter.ToSingle( data, offset + 8 ) );
	}
}
