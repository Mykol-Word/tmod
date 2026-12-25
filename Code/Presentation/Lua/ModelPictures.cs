using System;

// takes small pictures of models for the icons of menus
public sealed class ModelPictures
{
	public const int SIZE = 128;
	private const string KIND = "model:";
	private const int EACH_FRAME = 4;

	// pictures are taken again, since the engine shows nothing until a material is ready
	private const int TAKES = 3;
	private const float WAIT = 0.5f;
	private const float FIELD_OF_VIEW = 30;
	private static readonly Angles VIEW = new( 20, 215, 0 );
	private static readonly Color SHADE = new( 0.5f, 0.5f, 0.5f );

	private readonly ServerContent content;
	private readonly Dictionary<string, Texture> pictures = new();
	private readonly List<(string Model, int Takes, RealTimeUntil Due)> waiting = new();
	private Scene scene;
	private CameraComponent camera;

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
			var real = content.Models.Find( model );
			waiting.Remove( (model, takes, due) );

			// the server's own takes a while to be read
			var is_loading = real is null && content.Models.IsLoading( model );

			if ( !is_loading )
				Take( model, real?.Model );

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

		if ( model is null )
			StandInProps.Show( holder, path, default );
		else
			holder.AddComponent<ModelRenderer>().Model = model;

		if ( holder.GetComponentInChildren<ModelRenderer>() is { } renderer )
		{
			var bounds = renderer.Model.Bounds.Transform( renderer.LocalTransform );
			var distance = bounds.Size.Length / 2 / MathF.Sin( FIELD_OF_VIEW.DegreeToRadian() / 2 );
			camera.WorldRotation = VIEW;
			camera.WorldPosition = bounds.Center - camera.WorldRotation.Forward * MathF.Max( distance, 1 );
			camera.ZNear = MathF.Max( distance / 100, 0.1f );
			camera.ZFar = distance * 3;
			scene.GameTick( Time.Delta );
			camera.RenderToTexture( pictures[path] );
		}

		holder.DestroyImmediate();
	}

	private Scene MakeScene()
	{
		var made = new Scene { WantsSystemScene = false };
		using var scope = made.Push();
		camera = new GameObject( true, "camera" ).AddComponent<CameraComponent>();
		camera.BackgroundColor = Color.Transparent;
		camera.FieldOfView = FIELD_OF_VIEW;

		var sun = new GameObject( true, "light" ).AddComponent<DirectionalLight>();
		sun.WorldRotation = Rotation.From( 45, 240, 0 );
		sun.LightColor = Color.White * 1.5f;
		sun.Shadows = false;
		new GameObject( true, "shade" ).AddComponent<AmbientLight>().Color = SHADE;
		return made;
	}
}
