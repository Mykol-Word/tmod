using System;
using System.Threading.Tasks;

// shows a gmod map in the scene
public sealed class MapView
{
	private const float GAMMA = 2.2f;

	// maps store light with 1 as what shows a white surface as white
	private const float SUN_SCALE = 1f / 255f;
	private const float LAMP_SCALE = 1f / 100f;

	// how many layers of ever wider shadows the sun throws, each of which draws the world again
	private const int SUN_LAYERS = 2;
	private const float LAMP_RADIUS_SCALE = 30f;

	private readonly BspFile file;
	private readonly ServerContent content;
	private readonly Dictionary<int, Model> brush_models = new();
	private MapLight light;
	private MapSight sight;

	public GameObject Root { get; }

	// the sides of the map its sky is seen through, or null if it has none
	public Model SkySides { get; private set; }

	// the name of the sky the map asks for, empty if it does not
	public string SkyName => FindEntity( "worldspawn" )?.Get( "skyname" ) ?? "";
	public bool HasHdrLight => file.HasHdrLight;
	public BspCollision Collision { get; }

	// the solid parts of the props that belong to the map
	public BoxGrid<ConvexShape> PropShapes { get; } = new();

	// makes a part of a prop stop what moves
	public void AddPropShape( ConvexShape shape )
	{
		PropShapes.Add( shape, shape.Low, shape.High );
	}

	private MapView( BspFile file, BspCollision collision, ServerContent content, GameObject root )
	{
		this.file = file;
		Collision = collision;
		this.content = content;
		Root = root;
	}

	// builds a map from its file under an object, telling how far that is and throwing if it is malformed
	public static async Task<MapView> Load( byte[] contents, ServerContent content, GameObject parent, Action<float> on_progress )
	{
		var file = await GameTask.RunInThreadAsync( () => new BspFile( contents ) );
		var sky = await GameTask.RunInThreadAsync( () => file.GetSurfaces( 0, true ) );
		content.Files.AddFirst( await GameTask.RunInThreadAsync( file.OpenPak ) );

		var collision = await GameTask.RunInThreadAsync( file.MakeCollision );
		var pools = collision.FindPools().ToList();
		var surfaces = await GameTask.RunInThreadAsync( () => file.GetSurfaces( 0, false, pools.Count == 0 ) );
		var map = new MapView( file, collision, content, new GameObject( parent, true, "map" ) );
		var world = map.BuildModel( surfaces, 0 );
		map.light = file.Lightmap.HasLight ? await MapLight.Add( map.Root, file, map.Collision, await GameTask.RunInThreadAsync( () => LightStore.GetKey( contents ) ), on_progress ) : null;
		map.Root.AddComponent<MapRenderer>().Model = world;
		map.Root.AddComponent<ModelCollider>().Model = world;

		map.sight = map.Root.AddComponent<MapSight>();
		map.sight.Collision = collision;
		map.sight.Visibility = file.Visibility;

		map.AddOverlays( map.Root, false );
		map.AddContents( map.Root, false );
		MapWater.Add( map.Root, pools, map.FindWater( true ), map.FindWater( false ), map.AddWaterDetail() );

		map.SkySides = MakeSkySides( file.GetSkySides() );

		if ( file.Sky is not null )
			SkyRoom.Show( map.Root, file.Sky, room => map.FillSky( room, sky ) );

		return map;
	}

	// returns what the map's water looks like from above or below, or null if that is not known
	private WaterLook FindWater( bool is_above )
	{
		return file.FindWaterMaterial( is_above ) is { } name ? content.Materials.FindWater( name ) : null;
	}

	// returns the first entity of a kind, or null if the map has none
	private BspEntity FindEntity( string class_name )
	{
		return file.Entities.FirstOrDefault( entity => entity.ClassName == class_name );
	}

	// adds what decides which water is clear and mirrors the world
	private WaterDetail AddWaterDetail()
	{
		var detail = Root.AddComponent<WaterDetail>();
		detail.Sight = sight;
		detail.Reach = FindEntity( "water_lod_control" )?.Get( "cheapwaterenddistance" ).ToFloat( MapWater.USUAL_REACH ) ?? MapWater.USUAL_REACH;
		return detail;
	}

	// makes lamps flicker and switch by the patterns of their styles
	public void FollowPatterns( Func<int, string> find_pattern )
	{
		if ( light is not null )
			light.FindPattern = find_pattern;
	}

	// returns every flat side of the map or of one of its moving parts, by its number
	public List<BspFace> GetFaces( int model )
	{
		return file.GetFaces( model );
	}

	// returns a model of the sides the sky is seen through, or null if there are none
	private static Model MakeSkySides( BspSurface sides )
	{
		if ( sides.Indices.Count == 0 )
			return null;

		var mesh = new Mesh( Material.FromShader( SkyOpenings.SHADER ) );
		var vertices = sides.Vertices.Select( vertex => new MapVertex( vertex ) ).ToList();
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( sides.Indices.Count, sides.Indices );
		mesh.Bounds = BBox.FromPoints( vertices.Select( vertex => vertex.position ) );
		return Model.Builder.WithName( "map sky" ).AddMesh( mesh ).Create();
	}

	// adds the miniature room drawn as a distant skybox to its own scene
	private void FillSky( GameObject room, List<BspSurface> surfaces )
	{
		light?.AddTo( room );
		room.AddComponent<MapRenderer>().Model = BuildModel( surfaces, 0, true );
		AddOverlays( room, true );
		AddContents( room, true );
	}

	// adds the pictures laid over the map's surfaces, leaving out those that nothing here is like
	private void AddOverlays( GameObject target, bool in_sky )
	{
		var overlays = file.GetOverlays( in_sky )
			.Select( overlay => (Surface: overlay, Material: content.Materials.Find( overlay.Material.Name ) ?? StandInMaterials.ForOverlay( overlay.Material )) )
			.ToLookup( overlay => overlay.Material is not null );
		var found = overlays[true].ToList();

		if ( overlays[false].Any() )
			Log.Info( $"nothing here is like the map's {string.Join( ", ", overlays[false].Select( overlay => overlay.Surface.Material.Name ).Distinct() )}" );

		if ( found.Count == 0 )
			return;

		var builder = Model.Builder.WithName( "map overlays" );

		foreach ( var overlay in found )
		{
			builder.AddMesh( MakeMesh( overlay.Surface, overlay.Material ) );
		}

		var shown = target.AddComponent<MapRenderer>();
		shown.Model = builder.Create();
		shown.RenderType = ModelRenderer.ShadowRenderType.Off;
	}

	// adds the lights and props that are in the skybox room or outside it
	private void AddContents( GameObject target, bool in_sky )
	{
		foreach ( var entity in file.Entities )
		{
			// both are lit by the same sun, and the map's own light already holds that of its lamps
			if ( entity.ClassName == "light_environment" )
				AddSun( target, entity );
			else if ( light is null && entity.ClassName is "light" or "light_spot" && file.IsInSky( entity.Origin ) == in_sky )
				AddLamp( target, entity );
		}

		var fader = in_sky ? null : target.AddComponent<PropFader>();

		if ( fader is not null )
			fader.Sight = sight;

		var details = file.Details.Where( detail => file.IsInSky( detail.Position ) == in_sky ).ToLookup( detail => detail.Shape == DetailShape.Model );
		GroundDetail.Add( target, details[false], FindEntity( "worldspawn" ), FindEntity( "env_detail_controller" ), in_sky ? file.Sky : null, content.Materials );
		var small = details[true].Select( detail => new BspStaticProp( detail.Model, detail.Position, detail.Angles, 0, false, GroundDetail.USUAL_FADE ) );

		foreach ( var prop in file.StaticProps.Concat( small ).Where( prop => file.IsInSky( prop.Position ) == in_sky ) )
		{
			var view = new GameObject( target, true, prop.Model ).AddComponent<StaticPropView>();
			view.Prop = prop;
			view.Content = content;
			view.Map = this;
			view.Fader = fader;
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

	// returns what is left of a window that is one of the map's moving parts, or null if nothing is
	public Model GetBrokenPane( int index, GlassPane pane )
	{
		return BuildModel( file.GetSurfaces( index ).Select( pane.Cut ).Where( left => left.Indices.Count > 0 ).Take( 1 ).ToList(), index );
	}

	// returns a model with collision, or null if there is nothing to see
	private Model BuildModel( List<BspSurface> surfaces, int index, bool in_sky = false )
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
			builder.AddMesh( MakeMesh( surface, MakeMaterial( surface, in_sky ) ) );
			builder.AddCollisionMesh( surface.Vertices.Select( vertex => (Vector3)vertex.Position ).ToList(), surface.Indices, Enumerable.Repeat( kind, surface.Indices.Count / 3 ).ToList() );
		}

		return builder.Create();
	}

	// returns a mesh for one material's worth of triangles
	private static Mesh MakeMesh( BspSurface surface, Material material )
	{
		var vertices = surface.Vertices.Select( vertex => new MapVertex( vertex ) ).ToList();
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( surface.Indices.Count, surface.Indices );
		mesh.Bounds = BBox.FromPoints( vertices.Select( vertex => vertex.position ) );
		return mesh;
	}

	// returns the map's own material, or a stand-in with its average colour
	private Material MakeMaterial( BspSurface surface, bool in_sky )
	{
		// water in the skybox room goes on where that of the map ends
		if ( in_sky && content.Materials.FindWater( surface.Material.Name ) is { Colour: { } colour } )
			return MapWater.MakeFar( colour );

		return content.Materials.Find( surface.Material.Name ) ?? StandInMaterials.For( surface.Material, surface.IsFlat );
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
		sun.ShadowCascadeCount = SUN_LAYERS;
		sun.ContactShadows = false;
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

	// returns a colour channel from 0 to 255 as linear light
	private static float Linear( float channel )
	{
		return MathF.Pow( MathF.Max( 0, channel ) / 255f, GAMMA );
	}
}
