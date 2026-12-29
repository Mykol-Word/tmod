using System;

// cameras that take pictures of the real world from where lua wants them
public sealed class WorldViews
{
	private const int MAX_VIEWS = 8;
	private const int MAX_SIZE = 2048;

	private sealed class View
	{
		public CameraComponent Camera { get; init; }
		public Texture Texture { get; set; }
	}

	private readonly GameObject root;
	private readonly List<View> views = new();
	private int used;
	private int rendered;

	public WorldViews( GameObject root )
	{
		this.root = root;
	}

	// forgets the last frame
	public void Reset()
	{
		(used, rendered) = (0, 0);
	}

	// returns the texture that what a camera sees will be on, or null if there are too many
	public Texture Take( in StageCamera camera )
	{
		if ( used == MAX_VIEWS )
			return null;

		if ( used == views.Count )
			views.Add( Make() );

		var view = views[used++];
		var size = new Vector2( Math.Clamp( camera.Area.Width, 1, MAX_SIZE ), Math.Clamp( camera.Area.Height, 1, MAX_SIZE ) );

		if ( view.Texture?.Size != size )
		{
			view.Texture?.Dispose();
			view.Texture = Texture.CreateRenderTarget().WithSize( size ).WithFormat( ImageFormat.RGBA8888 ).Create();
		}

		view.Camera.WorldPosition = camera.Position;
		root.Scene.Get<MapSight>()?.Look( camera.Position );
		view.Camera.WorldRotation = Rotation.From( camera.Angles.X, camera.Angles.Y, camera.Angles.Z );
		view.Camera.FieldOfView = Math.Clamp( camera.FieldOfView, 1, 179 );
		Flatten( view.Camera, camera );
		return view.Texture;
	}

	// has a camera see everything equally large if lua's does
	public static void Flatten( CameraComponent camera, in StageCamera wanted )
	{
		camera.Orthographic = wanted.FlatHeight > 0;
		camera.OrthographicHeight = wanted.FlatHeight;
	}

	// takes the pictures of this frame that were not taken yet
	public void Render()
	{
		for ( ; rendered < used; rendered++ )
		{
			views[rendered].Camera.RenderToTexture( views[rendered].Texture );
		}
	}

	public void Delete()
	{
		foreach ( var view in views )
		{
			view.Texture?.Dispose();
		}
	}

	private View Make()
	{
		var main = root.Scene.Camera;
		var camera = new GameObject( root, true, "lua view" ).AddComponent<CameraComponent>( false );
		camera.IsMainCamera = false;
		camera.FovAxis = CameraComponent.Axis.Horizontal;
		camera.BackgroundColor = main.BackgroundColor;
		camera.ClearFlags = main.ClearFlags;
		camera.ZNear = main.ZNear;
		camera.ZFar = main.ZFar;
		camera.RenderExcludeTags.SetFrom( main.RenderExcludeTags );

		if ( main.GetComponent<SkyOpenings>() is { } openings )
			camera.AddComponent<SkyOpenings>().Sides = openings.Sides;

		return new View { Camera = camera };
	}
}
