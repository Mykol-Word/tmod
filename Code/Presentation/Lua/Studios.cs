using System;

// small scenes of their own for what lua draws through cameras of its own, like models on panels
public sealed class Studios
{
	private const int MAX_STUDIOS = 64;
	private const int MAX_SIZE = 2048;
	private const float NEAR = 1;
	private const float FAR = 30000;
	private static readonly Color SHADE = new( 0.45f, 0.45f, 0.45f );

	private sealed record Studio( Scene Scene, CameraComponent Camera, LuaStage Stage )
	{
		public Texture Texture { get; set; }
	}

	private readonly List<Studio> studios = new();
	private readonly LuaImages images;
	private int used;
	private int rendered;

	public Studios( LuaImages images )
	{
		this.images = images;
	}

	// forgets the last frame
	public void Reset()
	{
		(used, rendered) = (0, 0);
	}

	// returns an empty scene seen through a camera, and the texture it will be seen on, or null if there are too many
	public (IStage Stage, Texture Texture)? Take( in StageCamera camera )
	{
		if ( used == MAX_STUDIOS )
			return null;

		if ( used == studios.Count )
			studios.Add( Make() );

		var studio = studios[used++];
		var size = new Vector2( Math.Clamp( camera.Area.Width, 1, MAX_SIZE ), Math.Clamp( camera.Area.Height, 1, MAX_SIZE ) );

		if ( studio.Texture?.Size != size )
		{
			studio.Texture?.Dispose();
			studio.Texture = Texture.CreateRenderTarget().WithSize( size ).WithFormat( ImageFormat.RGBA8888 ).Create();
		}

		studio.Camera.WorldPosition = camera.Position;
		studio.Camera.WorldRotation = Rotation.From( camera.Angles.X, camera.Angles.Y, camera.Angles.Z );
		studio.Camera.FieldOfView = Math.Clamp( camera.FieldOfView, 1, 179 );
		WorldViews.Flatten( studio.Camera, camera );
		studio.Stage.Reset();
		return (studio.Stage, studio.Texture);
	}

	// takes the pictures of this frame that were not taken yet
	public void Render()
	{
		for ( ; rendered < used; rendered++ )
		{
			var studio = studios[rendered];
			studio.Stage.Finish();

			using ( studio.Scene.Push() )
			{
				studio.Scene.GameTick( Time.Delta );
			}

			studio.Camera.RenderToTexture( studio.Texture );
		}
	}

	public void Delete()
	{
		foreach ( var studio in studios )
		{
			studio.Stage.Delete();
			studio.Texture?.Dispose();
			studio.Scene.Destroy();
		}
	}

	private Studio Make()
	{
		var scene = new Scene { WantsSystemScene = false };

		using ( scene.Push() )
		{
			var camera = new GameObject( true, "camera" ).AddComponent<CameraComponent>();
			camera.BackgroundColor = Color.Transparent;
			camera.FovAxis = CameraComponent.Axis.Horizontal;
			camera.ZNear = NEAR;
			camera.ZFar = FAR;

			var sun = new GameObject( true, "light" ).AddComponent<DirectionalLight>();
			sun.WorldRotation = Rotation.From( 45, 200, 0 );
			sun.LightColor = Color.White;
			sun.Shadows = false;
			new GameObject( true, "shade" ).AddComponent<AmbientLight>().Color = SHADE;

			return new Studio( scene, camera, new LuaStage( new GameObject( true, "models" ), images ) );
		}
	}
}
