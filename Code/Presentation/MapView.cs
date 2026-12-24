using System;
using System.Threading.Tasks;

// shows a gmod map in the scene
public sealed class MapView
{
	private const float GAMMA = 2.2f;
	private const float SUN_SCALE = 1f / 200f;
	private const float LAMP_SCALE = 1f / 100f;
	private const float LAMP_RADIUS_SCALE = 30f;

	private readonly BspFile file;
	private readonly ServerContent content;
	private readonly Dictionary<int, Model> brush_models = new();

	public GameObject Root { get; }
	public BspCollision Collision { get; }

	// the solid parts of the props that belong to the map
	public List<ConvexShape> PropShapes { get; } = new();

	private MapView( BspFile file, BspCollision collision, ServerContent content, GameObject root )
	{
		this.file = file;
		Collision = collision;
		this.content = content;
		Root = root;
	}

	// builds a map from its file, throwing if it is malformed
	public static async Task<MapView> Load( byte[] contents, ServerContent content )
	{
		var file = await GameTask.RunInThreadAsync( () => new BspFile( contents ) );
		var surfaces = await GameTask.RunInThreadAsync( () => file.GetSurfaces( 0 ) );
		var sky = await GameTask.RunInThreadAsync( () => file.GetSurfaces( 0, true ) );
		content.Files.AddFirst( await GameTask.RunInThreadAsync( file.OpenPak ) );

		var map = new MapView( file, await GameTask.RunInThreadAsync( file.MakeCollision ), content, new GameObject( true, "map" ) );
		var world = map.BuildModel( surfaces, 0 );
		map.Root.AddComponent<ModelRenderer>().Model = world;
		map.Root.AddComponent<ModelCollider>().Model = world;

		map.AddContents( map.Root, false );

		if ( file.Sky is not null )
			SkyRoom.Show( map.Root, file.Sky, room => map.FillSky( room, sky ) );

		return map;
	}

	// adds the miniature room drawn as a distant skybox to its own scene
	private void FillSky( GameObject room, List<BspSurface> surfaces )
	{
		room.AddComponent<ModelRenderer>().Model = BuildModel( surfaces, 0 );
		AddContents( room, true );
	}

	// adds the lights and props that are in the skybox room or outside it
	private void AddContents( GameObject target, bool in_sky )
	{
		foreach ( var entity in file.Entities )
		{
			// both are lit by the same sun
			if ( entity.ClassName == "light_environment" )
				AddSun( target, entity );
			else if ( entity.ClassName is "light" or "light_spot" && file.IsInSky( entity.Origin ) == in_sky )
				AddLamp( target, entity );
		}

		foreach ( var prop in file.StaticProps.Where( prop => file.IsInSky( prop.Position ) == in_sky ) )
		{
			var view = new GameObject( target, true, prop.Model ).AddComponent<StaticPropView>();
			view.Prop = prop;
			view.Content = content;
			view.Map = this;
		}
	}

	// returns the shape of a door, lift or other moving part, or null if it has none
	public Model GetBrushModel( int index )
	{
		if ( index <= 0 || index >= file.ModelCount )
			return null;

		if ( !brush_models.TryGetValue( index, out var model ) )
			brush_models[index] = model = BuildModel( file.GetSurfaces( index ), index );

		return model;
	}

	// returns a model with collision, or null if there is nothing to see
	private Model BuildModel( List<BspSurface> surfaces, int index )
	{
		if ( surfaces.Count == 0 )
			return null;

		var builder = Model.Builder.WithName( $"map model {index}" );

		foreach ( var kind in GroundKind.All )
		{
			builder.AddSurface( Surface.FindByName( kind.SurfaceName ) );
		}

		foreach ( var surface in surfaces )
		{
			var kind = (byte)Array.IndexOf( GroundKind.All, GroundKind.For( surface.Material.Name, content.Files ) );
			builder.AddMesh( MakeMesh( surface ) );
			builder.AddCollisionMesh( surface.Vertices.Select( vertex => (Vector3)vertex.Position ).ToList(), surface.Indices, Enumerable.Repeat( kind, surface.Indices.Count / 3 ).ToList() );
		}

		return builder.Create();
	}

	// returns a mesh for one material's worth of triangles
	private Mesh MakeMesh( BspSurface surface )
	{
		var vertices = surface.Vertices.Select( vertex => new MapVertex( vertex ) ).ToList();
		var mesh = new Mesh( MakeMaterial( surface.Material ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( surface.Indices.Count, surface.Indices );
		mesh.Bounds = BBox.FromPoints( vertices.Select( vertex => vertex.position ) );
		return mesh;
	}

	// returns the map's own material, or a stand-in with its average colour
	private Material MakeMaterial( BspMaterial source )
	{
		var colour = new Color( Gamma( source.Colour.X ), Gamma( source.Colour.Y ), Gamma( source.Colour.Z ) );
		return content.Materials.Find( source.Name ) ?? StandInMaterials.For( source.Name, colour );
	}

	// adds the sun and the sky's ambient light
	private static void AddSun( GameObject root, BspEntity entity )
	{
		var target = new GameObject( root, true, entity.ClassName );
		var pitch = entity.GetNumbers( "pitch" ).FirstOrDefault( entity.Angles.X );
		target.WorldRotation = Rotation.From( -pitch, entity.Angles.Y, 0 );

		var sun = target.AddComponent<DirectionalLight>();
		sun.LightColor = ReadLight( entity, "_light", SUN_SCALE );
		sun.SkyColor = ReadLight( entity, "_ambient", SUN_SCALE );
		sun.Shadows = true;
	}

	// adds a lamp the map was lit by
	private static void AddLamp( GameObject root, BspEntity entity )
	{
		var target = new GameObject( root, true, entity.ClassName );
		target.WorldPosition = entity.Origin;

		var brightness = entity.GetNumbers( "_light" ).ElementAtOrDefault( 3 );
		var radius = MathF.Sqrt( brightness ) * LAMP_RADIUS_SCALE;

		if ( entity.ClassName == "light" )
		{
			var lamp = target.AddComponent<PointLight>();
			lamp.LightColor = ReadLight( entity, "_light", LAMP_SCALE );
			lamp.Radius = radius;
			lamp.Shadows = false;
			return;
		}

		var pitch = entity.GetNumbers( "pitch" ).FirstOrDefault( entity.Angles.X );
		target.WorldRotation = Rotation.From( -pitch, entity.Angles.Y, 0 );

		var spot = target.AddComponent<SpotLight>();
		spot.LightColor = ReadLight( entity, "_light", LAMP_SCALE );
		spot.Radius = radius;
		spot.ConeOuter = entity.GetNumbers( "_cone" ).FirstOrDefault( 45 );
		spot.ConeInner = entity.GetNumbers( "_inner_cone" ).FirstOrDefault( 30 );
		spot.Shadows = false;
	}

	// returns a light key's colour in linear light, scaled by its brightness
	private static Color ReadLight( BspEntity entity, string key, float scale )
	{
		var numbers = entity.GetNumbers( key );

		if ( numbers.Length < 4 )
			return Color.Black;

		var strength = numbers[3] * scale;
		return new Color( Linear( numbers[0] ) * strength, Linear( numbers[1] ) * strength, Linear( numbers[2] ) * strength );
	}

	// returns a linear colour channel as it is stored in textures
	private static float Gamma( float channel )
	{
		return MathF.Pow( channel.Clamp( 0, 1 ), 1 / GAMMA );
	}

	// returns a colour channel from 0 to 255 as linear light
	private static float Linear( float channel )
	{
		return MathF.Pow( MathF.Max( 0, channel ) / 255f, GAMMA );
	}
}
