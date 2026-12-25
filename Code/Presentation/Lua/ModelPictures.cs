using System;

// takes small pictures of models for the icons of menus
public sealed class ModelPictures
{
	public const int SIZE = 128;
	private const string KIND = "model:";
	private const string SHIPPED = ".vmdl";
	private const int EACH_FRAME = 4;

	// pictures are taken again, since the engine shows nothing until a material is ready
	private const int TAKES = 3;
	private const float WAIT = 0.5f;
	private const float FIELD_OF_VIEW = 30;
	private const string EYES = "eyes";

	// where gmod looks at faces from
	private const float FACE_FIELD_OF_VIEW = 10;
	private const float FACE_DISTANCE = 60;
	private const float FACE_DROP = 2;
	private const float FACE_REACH = 200;
	private static readonly Rotation FACE_VIEW = Rotation.From( -10, 160, 0 );

	private static readonly Angles VIEW = new( 20, 215, 0 );
	// what is behind faces
	private static readonly Color FACE_BACKGROUND = new( 0.12f, 0.14f, 0.16f );
	private static readonly Color SHADE = new( 0.5f, 0.5f, 0.5f );

	private readonly ServerContent content;
	private readonly Dictionary<string, Texture> pictures = new();
	private readonly List<(string Model, int Takes, RealTimeUntil Due)> waiting = new();
	private Scene scene;
	private CameraComponent camera;
	private CameraComponent portrait_camera;

	public ModelPictures( ServerContent content )
	{
		this.content = content;
	}

	// returns the path of the model that an image shows, or null if it shows something else
	public static string GetModel( string image )
	{
		return image.StartsWith( KIND ) ? image[KIND.Length..image.LastIndexOf( '.' )] : null;
	}

	// returns the texture that a model's picture is or will be on
	public Texture Find( string model )
	{
		if ( pictures.TryGetValue( model, out var known ) )
			return known;

		waiting.Add( (model, TAKES, 0) );
		return pictures[model] = Texture.CreateRenderTarget().WithSize( SIZE, SIZE ).WithFormat( ImageFormat.RGBA8888 ).Create();
	}

	// takes some of the pictures that were asked for
	public void Update()
	{
		foreach ( var (model, takes, due) in waiting.Where( entry => entry.Due ).Take( EACH_FRAME ).ToList() )
		{
			var real = model.EndsWith( SHIPPED ) ? null : content.Models.Find( model );
			waiting.Remove( (model, takes, due) );

			// the server's own takes a while to be read
			var is_loading = real is null && content.Models.IsLoading( model );

			if ( !is_loading )
				Take( model, model.EndsWith( SHIPPED ) ? Model.Load( model ) : real?.Model );

			if ( is_loading || takes > 1 )
				waiting.Add( (model, is_loading ? takes : takes - 1, WAIT) );
		}
	}

	public void Delete()
	{
		scene?.Destroy();

		foreach ( var picture in pictures.Values )
		{
			picture.Dispose();
		}
	}

	private void Take( string path, Model model )
	{
		scene ??= MakeScene();
		using var scope = scene.Push();
		var holder = new GameObject( true, "model" );

		StandInPerson person = null;

		if ( model is not null )
			holder.AddComponent<ModelRenderer>().Model = model;
		else if ( StandInSkeleton.Find( path ) is not null )
			person = new StandInPerson( StandInPerson.AddBody( holder ), path, 0 );
		else
			StandInProps.Show( holder, path, default );

		scene.GameTick( Time.Delta );
		var eyes = person is null ? model?.Attachments.Get( EYES )?.WorldTransform : StandInPerson.FindAttachment( EYES, person.GetBone, Rotation.Identity );

		if ( eyes is { } face )
		{
			portrait_camera.WorldRotation = face.Rotation * FACE_VIEW;
			portrait_camera.WorldPosition = face.Position - portrait_camera.WorldRotation.Forward * FACE_DISTANCE - portrait_camera.WorldRotation.Up * FACE_DROP;
			portrait_camera.ZNear = 1;
			portrait_camera.ZFar = FACE_REACH;
			portrait_camera.RenderToTexture( pictures[path] );
		}
		else if ( holder.GetComponentInChildren<ModelRenderer>() is { } renderer )
		{
			var bounds = renderer.Model.Bounds.Transform( renderer.LocalTransform );
			var distance = bounds.Size.Length / 2 / MathF.Sin( FIELD_OF_VIEW.DegreeToRadian() / 2 );
			camera.WorldRotation = VIEW;
			camera.WorldPosition = bounds.Center - camera.WorldRotation.Forward * MathF.Max( distance, 1 );
			camera.ZNear = MathF.Max( distance / 100, 0.1f );
			camera.ZFar = distance * 3;
			camera.RenderToTexture( pictures[path] );
		}

		holder.DestroyImmediate();
	}

	private Scene MakeScene()
	{
		var made = new Scene { WantsSystemScene = false };
		using var scope = made.Push();
		camera = MakeCamera( FIELD_OF_VIEW, Color.Transparent );
		portrait_camera = MakeCamera( FACE_FIELD_OF_VIEW, FACE_BACKGROUND );
		portrait_camera.AddComponent<SolidPicture>();

		var sun = new GameObject( true, "light" ).AddComponent<DirectionalLight>();
		sun.WorldRotation = Rotation.From( 45, 240, 0 );
		sun.LightColor = Color.White * 1.5f;
		sun.Shadows = false;
		new GameObject( true, "shade" ).AddComponent<AmbientLight>().Color = SHADE;
		return made;
	}

	private static CameraComponent MakeCamera( float field_of_view, Color background )
	{
		var made = new GameObject( true, "camera" ).AddComponent<CameraComponent>();
		made.FieldOfView = field_of_view;
		made.BackgroundColor = background;
		return made;
	}
}
