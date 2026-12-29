using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Vector = System.Numerics.Vector3;

// a compiled source engine map
public sealed class BspFile
{
	private const float FLAT = 0.7f;
	private const int MAGIC = 0x50534256;
	private const int LZMA_MAGIC = 0x414d5a4c;
	private const int LZMA_HEADER = 17;
	private const int LUMP_ENTRY = 16;
	private const int LUMPS = 64;
	private const int ENTITIES = 0;
	private const int PLANES = 1;
	private const int TEXTURE_DATA = 2;
	private const int VERTICES = 3;
	private const int VISIBILITY = 4;
	private const int NODES = 5;
	private const int TEXTURE_INFO = 6;
	private const int FACES = 7;
	private const int LIGHT = 8;
	private const int LEAVES = 10;
	private const int LIGHTS = 15;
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
	private const int REFLECTIONS = 42;
	private const int TEXTURE_NAMES = 43;
	private const int TEXTURE_NAME_OFFSETS = 44;
	private const int OVERLAYS = 45;
	private const int LIGHT_HDR = 53;
	private const int LIGHTS_HDR = 54;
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
	private const int REFLECTION_SIZE = 16;
	private const int OVERLAY_SIZE = 352;
	private const int OVERLAY_FACES = 64;
	private const float OVERLAY_GAP = 0.1f;
	private const int STATIC_PROPS = 0x73707270;
	private const int DETAILS = 0x64707270;
	private const float MOST_BLEND = 255f;
	private const int DISPLACEMENT_SIZE = 176;
	private const int DISPLACEMENT_VERTEX_SIZE = 20;
	private const int MIN_POWER = 2;
	private const int MAX_POWER = 4;

	// sky, triggers, nodraw, hint and skip surfaces, which are never drawn
	private const int SKY_FLAGS = 0x2 | 0x4;
	private const int INVISIBLE_FLAGS = 0x2 | 0x4 | 0x40 | 0x80 | 0x100 | 0x200;

	// water and see through surfaces, which let light past
	private const int WATER_FLAG = 0x8;
	private const int CLEAR_FLAGS = WATER_FLAG | 0x10;
	private const int BUMPED_FLAG = 0x800;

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
	public IReadOnlyList<BspDetail> Details { get; }
	public BspVisibility Visibility { get; }
	public int ModelCount => models.Length / MODEL_SIZE;

	// true if the map was made for eyes that get used to dark and bright places
	public bool HasHdrLight { get; }

	// the light the map was given when it was made, and what gave it
	public BspLightmap Lightmap { get; }
	public IReadOnlyList<BspLight> Lights { get; }

	// where the map was made to have pictures taken for shiny surfaces
	public IReadOnlyList<Vector> Reflections { get; }

	// where the miniature room drawn as a distant skybox is seen from, or null if there is none
	public BspSky Sky { get; }

	// returns what servers compare maps by, which leaves out the entities, throwing if it is not a map
	public static byte[] GetHash( byte[] file )
	{
		if ( file.Length < 8 + LUMPS * LUMP_ENTRY || BitConverter.ToInt32( file ) != MAGIC )
			throw new InvalidDataException( "not a source engine map" );

		var compared = new MemoryStream( file.Length );

		for ( var i = 0; i < LUMPS; i++ )
		{
			var start = BitConverter.ToInt32( file, 8 + i * LUMP_ENTRY );
			var length = BitConverter.ToInt32( file, 8 + i * LUMP_ENTRY + 4 );

			if ( start < 0 || length < 0 || (long)start + length > file.Length || compared.Length + length > file.Length )
				throw new InvalidDataException( $"section {i} of the map is not in the file" );

			if ( i != ENTITIES )
				compared.Write( file, start, length );
		}

		return MD5.HashData( compared.ToArray() );
	}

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

		var places = new ByteView( ReadLump( REFLECTIONS ) );
		Reflections = Enumerable.Range( 0, places.Length / REFLECTION_SIZE ).Select( i => i * REFLECTION_SIZE ).Select( i => new Vector( places.Int( i ), places.Int( i + 4 ), places.Int( i + 8 ) ) ).ToList();
		Visibility = new BspVisibility( ReadLump( VISIBILITY ) );
		StaticProps = BspStaticProp.ReadAll( ReadGameLump( STATIC_PROPS ) );
		Details = BspDetail.ReadAll( ReadGameLump( DETAILS, BspDetail.VERSION ) );

		HasHdrLight = ReadLump( LIGHT_HDR ).Length > 0;

		// maps lit only for hdr keep their faces and light elsewhere
		var is_hdr = faces.Length == 0 || ReadLump( LIGHT ).Length == 0 && ReadLump( LIGHT_HDR ).Length > 0;

		if ( is_hdr && ReadLump( FACES_HDR ) is { Length: > 0 } hdr_faces )
			faces = hdr_faces;

		Lights = BspLight.ReadAll( ReadLump( is_hdr ? LIGHTS_HDR : LIGHTS ) );
		var sun_style = Lights.FirstOrDefault( light => light.Kind == BspLightKind.Sun )?.Style ?? 0;
		Lightmap = new BspLightmap( faces, ReadLump( is_hdr ? LIGHT_HDR : LIGHT ), IsBumped, sun_style );

		if ( Entities.FirstOrDefault( entity => entity.ClassName == "sky_camera" ) is { } sky )
		{
			sky_area = FindArea( sky.Origin );
			Sky = new BspSky( sky.Origin, sky.GetNumbers( "scale" ).FirstOrDefault( DEFAULT_SKY_SCALE ) );
		}
	}

	private bool IsBumped( int face )
	{
		return (GetFlags( face * FACE_SIZE ) & BUMPED_FLAG) != 0;
	}

	// returns valve's flags about what covers a face
	private int GetFlags( int face )
	{
		var info = BitConverter.ToInt16( faces, face + 10 ) * TEXTURE_INFO_SIZE;
		return info < 0 ? INVISIBLE_FLAGS & ~SKY_FLAGS : BitConverter.ToInt32( texture_info, info + 64 );
	}

	// returns the triangles of the world that light bounces off or comes through, and of its parts what moves is left out
	public List<BspLitTriangle> GetLitTriangles()
	{
		var triangles = new List<BspLitTriangle>();
		var first = BitConverter.ToInt32( models, 40 );
		var count = BitConverter.ToInt32( models, 44 );

		for ( var i = first; i < first + count; i++ )
		{
			var flags = GetFlags( i * FACE_SIZE );
			var is_sky = (flags & SKY_FLAGS) != 0;

			if ( !is_sky && (flags & (INVISIBLE_FLAGS | CLEAR_FLAGS)) != 0 )
				continue;

			var colour = materials[BitConverter.ToInt32( texture_info, BitConverter.ToInt16( faces, i * FACE_SIZE + 10 ) * TEXTURE_INFO_SIZE + 68 )].Colour;
			var surface = new BspSurface();
			AddTriangles( i * FACE_SIZE, surface );

			for ( var j = 0; j < surface.Indices.Count; j += 3 )
			{
				triangles.Add( new BspLitTriangle( surface.Vertices[surface.Indices[j]], surface.Vertices[surface.Indices[j + 1]], surface.Vertices[surface.Indices[j + 2]], colour, is_sky ) );
			}
		}

		return triangles;
	}

	// returns every lit face with the points its light was measured at, row by row
	public IEnumerable<(BspLightmap.Piece Piece, Vector Normal, Vector[] Points)> GetLitFaces()
	{
		for ( var i = 0; i < faces.Length / FACE_SIZE; i++ )
		{
			if ( Lightmap[i] is { Width: > 0 } piece && (GetFlags( i * FACE_SIZE ) & INVISIBLE_FLAGS) == 0 )
				yield return (piece, ReadVector( planes, BitConverter.ToUInt16( faces, i * FACE_SIZE ) * PLANE_SIZE ), GetLitPoints( i * FACE_SIZE, piece ));
		}
	}

	private Vector[] GetLitPoints( int face, BspLightmap.Piece piece )
	{
		var points = new Vector[piece.Width * piece.Height];
		var corners = ReadCorners( face );
		var displacement = BitConverter.ToInt16( faces, face + 12 );

		if ( displacement >= 0 )
		{
			var (_, raised, _, size) = ReadGrid( displacement * DISPLACEMENT_SIZE, corners );

			for ( var i = 0; i < points.Length; i++ )
			{
				var across = i % piece.Width * (size - 1f) / Math.Max( 1, piece.Width - 1 );
				var along = i / piece.Width * (size - 1f) / Math.Max( 1, piece.Height - 1 );
				var (column, row) = (Math.Min( (int)across, size - 2 ), Math.Min( (int)along, size - 2 ));
				var near = Vector.Lerp( raised[row * size + column], raised[row * size + column + 1], across - column );
				var far = Vector.Lerp( raised[(row + 1) * size + column], raised[(row + 1) * size + column + 1], across - column );
				points[i] = Vector.Lerp( near, far, along - row );
			}

			return points;
		}

		// the point is where the planes of its column, its row and the face meet
		var plane = BitConverter.ToUInt16( faces, face ) * PLANE_SIZE;
		var normal = ReadVector( planes, plane );
		var info = BitConverter.ToInt16( faces, face + 10 ) * TEXTURE_INFO_SIZE;
		var (right, down) = (ReadVector( texture_info, info + 32 ), ReadVector( texture_info, info + 48 ));
		var scale = Vector.Dot( Vector.Cross( right, down ), normal );

		if ( scale == 0 )
			return points;

		for ( var i = 0; i < points.Length; i++ )
		{
			var column = i % piece.Width + BitConverter.ToInt32( faces, face + 28 ) - BitConverter.ToSingle( texture_info, info + 44 );
			var row = i / piece.Width + BitConverter.ToInt32( faces, face + 32 ) - BitConverter.ToSingle( texture_info, info + 60 );
			var point = (Vector.Cross( down, normal ) * column + Vector.Cross( normal, right ) * row + Vector.Cross( right, down ) * BitConverter.ToSingle( planes, plane + 12 )) / scale;
			points[i] = MoveInside( point, corners, normal );
		}

		return points;
	}

	// returns a point moved inside the outline of its face, since light is measured in whole squares that stick out
	private static Vector MoveInside( Vector point, Vector[] corners, Vector normal )
	{
		for ( var i = 0; i < corners.Length; i++ )
		{
			var edge = corners[(i + 1) % corners.Length] - corners[i];

			if ( edge.LengthSquared() < 0.0001f )
				continue;

			var outward = Vector.Normalize( Vector.Cross( normal, edge ) );
			var past = Vector.Dot( point - corners[i], outward ) + 1;

			if ( past > 0 )
				point -= outward * past;
		}

		return point;
	}

	// returns the material of the map's water seen from above or below, or null if it has none
	public string FindWaterMaterial( bool is_above )
	{
		return Enumerable.Range( 0, faces.Length / FACE_SIZE ).Where( face => (GetFlags( face * FACE_SIZE ) & WATER_FLAG) != 0 )
			.Where( face => ReadVector( planes, BitConverter.ToUInt16( faces, face * FACE_SIZE ) * PLANE_SIZE ).Z > 0 == is_above )
			.Select( face => materials[BitConverter.ToInt32( texture_info, BitConverter.ToInt16( faces, face * FACE_SIZE + 10 ) * TEXTURE_INFO_SIZE + 68 )].Name )
			.FirstOrDefault();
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

	// returns the visible surfaces of a model that are in the skybox room or outside it, where model 0 is the world and the rest belong to entities, with or without those of water
	public List<BspSurface> GetSurfaces( int model, bool in_sky = false, bool has_water = true )
	{
		var surfaces = new Dictionary<(BspMaterial, bool), BspSurface>();
		var first = BitConverter.ToInt32( models, model * MODEL_SIZE + 40 );
		var count = BitConverter.ToInt32( models, model * MODEL_SIZE + 44 );

		for ( var i = first; i < first + count; i++ )
		{
			if ( has_water || (GetFlags( i * FACE_SIZE ) & WATER_FLAG) == 0 )
				AddFace( i * FACE_SIZE, surfaces, in_sky );
		}

		return RemoveEmpty( surfaces.Values );
	}

	// returns the sides of the world through which the sky is seen, without those of the miniature one
	public BspSurface GetSkySides()
	{
		var sides = new BspSurface();
		var first = BitConverter.ToInt32( models, 40 );
		var count = BitConverter.ToInt32( models, 44 );

		for ( var face = first * FACE_SIZE; face < (first + count) * FACE_SIZE; face += FACE_SIZE )
		{
			if ( (GetFlags( face ) & SKY_FLAGS) != 0 && !IsInSky( GetMiddle( face ) ) )
				AddTriangles( face, sides );
		}

		return sides;
	}

	// returns every flat side of a model, where model 0 is the world and the rest belong to entities
	public List<BspFace> GetFaces( int model )
	{
		if ( model < 0 || model >= ModelCount )
			return [];

		var covers = ReadCovers();
		var first = BitConverter.ToInt32( models, model * MODEL_SIZE + 40 );
		var count = BitConverter.ToInt32( models, model * MODEL_SIZE + 44 );
		return Enumerable.Range( first, count ).Select( face => ReadFace( face * FACE_SIZE, covers ) ).ToList();
	}

	private BspFace ReadFace( int face, List<BspCover> covers )
	{
		var plane = BitConverter.ToUInt16( faces, face ) * PLANE_SIZE;
		return new BspFace( covers.ElementAtOrDefault( BitConverter.ToInt16( faces, face + 10 ) ), ReadVector( planes, plane ), BitConverter.ToSingle( planes, plane + 12 ), ReadCorners( face ) );
	}

	// returns the pictures laid over surfaces that are in the skybox room or outside it, each cut to the faces it covers
	public List<BspSurface> GetOverlays( bool in_sky )
	{
		var data = ReadLump( OVERLAYS );
		var overlays = new List<BspSurface>();

		for ( var i = 0; i + OVERLAY_SIZE <= data.Length; i += OVERLAY_SIZE )
		{
			var origin = ReadVector( data, i + 328 );

			if ( IsInSky( origin + ReadVector( data, i + 340 ) ) == in_sky )
				overlays.Add( ReadOverlay( data, i, origin ) );
		}

		return RemoveEmpty( overlays );
	}

	// returns the surfaces that have something to show
	private static List<BspSurface> RemoveEmpty( IEnumerable<BspSurface> surfaces )
	{
		return surfaces.Where( surface => surface.Indices.Count > 0 ).ToList();
	}

	private BspSurface ReadOverlay( byte[] data, int overlay, Vector origin )
	{
		var info = BitConverter.ToInt16( data, overlay + 4 ) * TEXTURE_INFO_SIZE;
		var count = BitConverter.ToUInt16( data, overlay + 6 );
		var normal = ReadVector( data, overlay + 340 );
		var places = Enumerable.Range( 0, 4 ).Select( i => ReadVector( data, overlay + 280 + i * VECTOR_SIZE ) ).ToArray();

		// the third number of each corner holds part of the direction the corners are measured along
		var across = new Vector( places[0].Z, places[1].Z, places[2].Z );
		var up = Vector.Cross( normal, across ) * (places[3].Z == 1 ? -1 : 1);
		var (left, right) = (BitConverter.ToSingle( data, overlay + 264 ), BitConverter.ToSingle( data, overlay + 268 ));
		var (top, bottom) = (BitConverter.ToSingle( data, overlay + 272 ), BitConverter.ToSingle( data, overlay + 276 ));
		var corners = places.Select( place => origin + across * place.X + up * place.Y ).ToArray();
		var shape = new OverlayShape( corners, [(left, top), (left, bottom), (right, bottom), (right, top)], normal, OVERLAY_GAP * (1 + (count >> 14)) );
		var surface = new BspSurface { Material = materials[BitConverter.ToInt32( texture_info, info + 68 )] };

		for ( var i = 0; i < Math.Min( count & 0x3fff, OVERLAY_FACES ); i++ )
		{
			var covered = new BspSurface();
			AddTriangles( BitConverter.ToInt32( data, overlay + 8 + i * 4 ) * FACE_SIZE, covered );
			shape.Cover( covered, surface );
		}

		return surface;
	}

	// adds one face to the surface of its material, unless it is on the other side of the skybox
	private void AddFace( int face, Dictionary<(BspMaterial, bool), BspSurface> surfaces, bool in_sky )
	{
		var info = BitConverter.ToInt16( faces, face + 10 ) * TEXTURE_INFO_SIZE;

		if ( info < 0 || (BitConverter.ToInt32( texture_info, info + 64 ) & INVISIBLE_FLAGS) != 0 )
			return;

		if ( IsInSky( GetMiddle( face ) ) != in_sky )
			return;

		var material = materials[BitConverter.ToInt32( texture_info, info + 68 )];

		var is_flat = MathF.Abs( ReadVector( planes, BitConverter.ToUInt16( faces, face ) * PLANE_SIZE ).Z ) > FLAT;

		if ( !surfaces.TryGetValue( (material, is_flat), out var surface ) )
			surfaces[(material, is_flat)] = surface = new BspSurface { Material = material, IsFlat = is_flat };

		AddTriangles( face, surface );
	}

	// returns a place just in front of the middle of a face
	private Vector GetMiddle( int face )
	{
		var corners = ReadCorners( face );
		var normal = ReadVector( planes, BitConverter.ToUInt16( faces, face ) * PLANE_SIZE );
		return corners.Aggregate( Vector.Zero, ( sum, corner ) => sum + corner ) / Math.Max( 1, corners.Length ) + normal;
	}

	// adds the triangles of a face, or of the terrain that replaces it
	private void AddTriangles( int face, BspSurface surface )
	{
		var corners = ReadCorners( face );
		var normal = ReadVector( planes, BitConverter.ToUInt16( faces, face ) * PLANE_SIZE );
		var displacement = BitConverter.ToInt16( faces, face + 12 );

		if ( displacement >= 0 )
		{
			AddDisplacement( face, displacement * DISPLACEMENT_SIZE, corners, normal, surface );
			return;
		}

		var start = surface.Vertices.Count;

		foreach ( var corner in corners )
		{
			surface.Vertices.Add( MakeVertex( corner, corner, normal, face, 0 ) );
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
	private void AddDisplacement( int face, int displacement, Vector[] corners, Vector face_normal, BspSurface surface )
	{
		var (flat, raised, blends, size) = ReadGrid( displacement, corners );
		var start = surface.Vertices.Count;
		var piece = Lightmap[face / FACE_SIZE];

		for ( var i = 0; i < flat.Length; i++ )
		{
			var vertex = MakeVertex( raised[i], flat[i], GridNormal( raised, size, i, face_normal ), face, blends[i] );

			// the light of terrain is spread evenly over it, however it is textured
			if ( piece.Width > 0 )
				vertex = vertex with { LightU = piece.X + 0.5f + i % size * (piece.Width - 1) / (size - 1f), LightV = piece.Y + 0.5f + i / size * (piece.Height - 1) / (size - 1f) };

			surface.Vertices.Add( vertex );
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
	private BspVertex MakeVertex( Vector position, Vector flat, Vector normal, int face, float blend )
	{
		var info = BitConverter.ToInt16( faces, face + 10 ) * TEXTURE_INFO_SIZE;
		var material = materials[BitConverter.ToInt32( texture_info, info + 68 )];
		var across = ReadVector( texture_info, info );
		var down = ReadVector( texture_info, info + 16 );
		var tangent = across.LengthSquared() > 0 ? Vector.Normalize( across ) : Vector.UnitX;
		var side = Vector.Dot( Vector.Cross( normal, tangent ), down ) < 0 ? 1 : -1;
		var (light_u, light_v) = (0.5f, 0.5f);

		if ( Lightmap[face / FACE_SIZE] is { Width: > 0 } piece )
		{
			light_u = piece.X + 0.5f + Math.Clamp( Project( flat, info + 32 ) - BitConverter.ToInt32( faces, face + 28 ), 0, piece.Width - 1 );
			light_v = piece.Y + 0.5f + Math.Clamp( Project( flat, info + 48 ) - BitConverter.ToInt32( faces, face + 32 ), 0, piece.Height - 1 );
		}

		return new BspVertex( position, normal, tangent, side, Project( flat, info ) / material.Width, Project( flat, info + 16 ) / material.Height, blend, light_u, light_v );
	}

	// returns how far along one of a texture's directions a point is
	private float Project( Vector point, int direction )
	{
		return Vector.Dot( point, ReadVector( texture_info, direction ) ) + BitConverter.ToSingle( texture_info, direction + 12 );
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

	// returns a section that belongs to the game rather than the engine, or nothing if the map has none of a wanted version
	private byte[] ReadGameLump( int id, int? version = null )
	{
		var view = new ByteView( file );
		var list = view.Int( 8 + GAME_LUMPS * LUMP_ENTRY );

		if ( view.Int( 8 + GAME_LUMPS * LUMP_ENTRY + 4 ) < 4 )
			return [];

		for ( var i = 0; i < view.Count( list, GAME_LUMP_SIZE ); i++ )
		{
			var entry = list + 4 + i * GAME_LUMP_SIZE;

			if ( view.Int( entry ) != id || version is not null && view.UShort( entry + 6 ) != version )
				continue;

			var start = view.Int( entry + 8 );

			if ( (view.UShort( entry + 4 ) & 1) == 0 )
				return Unpack( view.Slice( start, view.Int( entry + 12 ) ) );

			// a packed section gives the size it unpacks to, and ends where the next one starts or with the rest of them
			var next = view.Int( entry + GAME_LUMP_SIZE + 8 );
			return Unpack( view.Slice( start, (next > start ? next : list + view.Int( 8 + GAME_LUMPS * LUMP_ENTRY + 4 )) - start ) );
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
