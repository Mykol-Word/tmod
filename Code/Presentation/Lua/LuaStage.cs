using System;
using Vector = System.Numerics.Vector3;

// shows what lua draws in a scene
public sealed class LuaStage : IStage
{
	private readonly Scene scene;
	private readonly LuaImages images;
	private readonly StageShapes shapes;

	// shapes that show through everything in front of them
	private readonly StageShapes front_shapes;
	private readonly StageModels models;
	private readonly List<StagePlane> planes = new();
	private readonly HashSet<EntityView> changed = new();
	private int used_planes;

	// the server's entities as they are shown here, or null if they are not
	public WorldView World { get; set; }

	public LuaStage( GameObject root, LuaImages images )
	{
		scene = root.Scene;
		this.images = images;
		shapes = new StageShapes( scene.SceneWorld );
		front_shapes = new StageShapes( scene.SceneWorld ) { RenderLayer = SceneRenderLayer.OverlayWithoutDepth };
		models = new StageModels( root, images );
	}

	// forgets the last frame
	public void Reset()
	{
		shapes.Reset();
		front_shapes.Reset();
		models.Reset();
		used_planes = 0;
	}

	// hides what was not drawn since the last reset, and draws what goes into textures
	public void Finish()
	{
		models.Finish();

		foreach ( var view in changed.Where( view => view.IsValid() ) )
		{
			view.FinishLua();
		}

		changed.Clear();

		for ( var i = 0; i < planes.Count; i++ )
		{
			planes[i].Finish( i < used_planes );
		}
	}

	public void Delete()
	{
		shapes.Delete();
		front_shapes.Delete();

		foreach ( var plane in planes )
		{
			plane.Delete();
		}
	}

	public ICanvas AddPlane( Vector position, Vector angles, float scale )
	{
		if ( used_planes == planes.Count )
			planes.Add( new StagePlane( scene, images ) );

		return planes[used_planes++].Begin( position, angles, scale );
	}

	public void DrawTriangles( LuaMaterial material, StageCorner[] corners, bool ignores_depth )
	{
		if ( images.FindShape( material ) is not { } shown )
			return;

		(ignores_depth ? front_shapes : shapes).Add( shown, Array.ConvertAll( corners, corner => new Vertex( corner.Position, new Vector4( corner.U, corner.V, 0, 0 ), new Color32( corner.Colour.Red, corner.Colour.Green, corner.Colour.Blue, corner.Colour.Alpha ) ) { Normal = Vector3.Up, Tangent = new Vector4( 1, 0, 0, 1 ) } ) );
	}

	public void DrawModel( in StageModel model )
	{
		if ( World?.FindIndex( model.Entity.Index ) is not { IsDrawnByLua: false } view )
		{
			models.Draw( model );
			return;
		}

		view.ShowByLua( true, model.Colour, images.FindSurface( model.Material ) );
		changed.Add( view );
	}

	public void HideModel( LuaEntity entity )
	{
		if ( World?.FindIndex( entity.Index ) is not { } view )
			return;

		view.ShowByLua( false, default, null );
		changed.Add( view );
	}
}
