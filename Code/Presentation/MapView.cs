using System;
using System.Threading.Tasks;

// shows a gmod map in the scene
public static class MapView
{
	private const string BASE_MATERIAL = "materials/default/white.vmat";
	private const float GAMMA = 2.2f;
	private const float EYE_HEIGHT = 64f;
	private const float SUN_SCALE = 1f / 200f;
	private const float LAMP_SCALE = 1f / 100f;
	private const float LAMP_RADIUS_SCALE = 30f;

	// builds a map from its file, throwing if it is malformed
	public static async Task<GameObject> Load( byte[] file )
	{
		var map = await GameTask.RunInThreadAsync( () => new BspFile( file ) );
		var root = Game.ActiveScene.CreateObject();
		root.Name = "map";

		await AddModel( root, map, 0, null );

		foreach ( var entity in map.Entities )
		{
			await AddEntity( root, map, entity );
		}

		if ( map.Entities.FirstOrDefault( entity => entity.ClassName == "info_player_start" ) is { } start )
		{
			root.Scene.Camera.WorldPosition = (Vector3)start.Origin + Vector3.Up * EYE_HEIGHT;
			root.Scene.Camera.WorldRotation = Rotation.From( start.Angles.X, start.Angles.Y, 0 );
		}

		return root;
	}

	// adds the parts of a map entity that can be seen
	private static async Task AddEntity( GameObject root, BspFile map, BspEntity entity )
	{
		var model = entity.Get( "model" );

		if ( model.StartsWith( '*' ) && int.TryParse( model.AsSpan( 1 ), out var index ) && index > 0 && index < map.ModelCount )
			await AddModel( root, map, index, entity );
		else if ( entity.ClassName == "light_environment" )
			AddSun( root, entity );
		else if ( entity.ClassName is "light" or "light_spot" )
			AddLamp( root, entity );
	}

	// adds one of the map's brush models, with collision
	private static async Task AddModel( GameObject root, BspFile map, int index, BspEntity entity )
	{
		var surfaces = await GameTask.RunInThreadAsync( () => map.GetSurfaces( index ) );

		if ( surfaces.Count == 0 )
			return;

		var builder = Model.Builder.WithName( $"map model {index}" );

		foreach ( var surface in surfaces )
		{
			builder.AddMesh( MakeMesh( surface ) );
			builder.AddCollisionMesh( surface.Vertices.Select( vertex => (Vector3)vertex.Position ).ToList(), surface.Indices );
		}

		var target = new GameObject( root, true, entity?.ClassName ?? "world" );

		if ( entity is not null )
			target.LocalPosition = entity.Origin;

		var model = builder.Create();
		target.AddComponent<ModelRenderer>().Model = model;
		target.AddComponent<ModelCollider>().Model = model;
	}

	// returns a mesh for one material's worth of triangles
	private static Mesh MakeMesh( BspSurface surface )
	{
		var vertices = surface.Vertices.Select( vertex => new SimpleVertex( vertex.Position, vertex.Normal, vertex.Tangent, new Vector2( vertex.U, vertex.V ) ) ).ToList();
		var mesh = new Mesh( MakeMaterial( surface.Material ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( surface.Indices.Count, surface.Indices );
		mesh.Bounds = BBox.FromPoints( vertices.Select( vertex => vertex.position ) );
		return mesh;
	}

	// returns a stand-in with the material's average colour, until its textures can be read
	private static Material MakeMaterial( BspMaterial source )
	{
		var material = Material.Load( BASE_MATERIAL ).CreateCopy();
		material.Set( "g_vColorTint", new Color( Gamma( source.Colour.X ), Gamma( source.Colour.Y ), Gamma( source.Colour.Z ) ) );
		return material;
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
