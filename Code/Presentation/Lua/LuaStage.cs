using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

// shows what lua draws in a scene
public sealed class LuaStage : IStage
{
	private const string HANDS = "gmod_hands";

	private readonly Scene scene;
	private readonly LuaImages images;
	private readonly StageShapes shapes;
	private readonly StageClouds clouds;

	// shapes that bend what is behind them, for which that is copied first
	private readonly StageShapes lenses;

	// shapes that show through everything in front of them
	private readonly StageShapes front_shapes;
	private readonly StageModels models;
	private readonly StageLights lights;
	private readonly StageOutlines outlines;
	private readonly StageMeshes meshes = new();
	private readonly List<StagePlane> planes = new();
	private readonly HashSet<EntityView> changed = new();
	private int used_planes;

	// the server's entities as they are shown here, or null if they are not
	public WorldView World { get; set; }

	// the models lua draws that are not the server's entities
	public StageModels Models => models;

	// the weapon in the player's own view
	public ViewWeapon ViewWeapon { get => models.ViewWeapon; set => models.ViewWeapon = value; }

	public LuaStage( GameObject root, LuaImages images )
	{
		scene = root.Scene;
		this.images = images;
		shapes = new StageShapes( scene.SceneWorld );
		clouds = new StageClouds( scene );
		lenses = new StageShapes( scene.SceneWorld ) { SeesFrame = true };
		front_shapes = new StageShapes( scene.SceneWorld );
		models = new StageModels( root, images );
		lights = new StageLights( root, images );
		outlines = new StageOutlines( root );
	}

	// forgets the last frame
	public void Reset()
	{
		shapes.Reset();
		clouds.Reset();
		lenses.Reset();
		lenses.RenderingEnabled = false;
		front_shapes.Reset();
		models.Reset();
		lights.Reset();
		outlines.Reset();
		used_planes = 0;
	}

	// hides what was not drawn since the last reset, and draws what goes into textures
	public void Finish()
	{
		meshes.Finish();
		clouds.Finish();
		models.Finish();
		lights.Finish();
		outlines.Finish();
		ViewWeapon?.FinishLua();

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
		clouds.Delete();
		lenses.Delete();
		front_shapes.Delete();
		meshes.Delete();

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

	public bool DrawMesh( LuaMaterial material, LuaMesh mesh, in Matrix4x4 transform, bool ignores_depth )
	{
		if ( material is { IsLens: true } or { IsParticle: true } || meshes.Find( mesh ) is not { } corners )
			return false;

		if ( ignores_depth && images.FindFrontShape( material ) is { } front )
			front_shapes.Add( front.Material, corners, transform, front.Attributes );
		else if ( !ignores_depth && images.FindShape( material ) is { } shown )
			shapes.Add( shown, corners, transform );

		return true;
	}

	public void DrawTriangles( LuaMaterial material, ReadOnlySpan<StageCorner> corners, bool ignores_depth )
	{
		// the engine has a layer for what is in front, but never lets go of what is in it where the world is seen in water
		if ( material is { IsLens: true } )
		{
			if ( images.FindShape( material ) is not { } lens )
				return;

			lenses.Add( lens, corners );
			lenses.RenderingEnabled = true;
		}
		else if ( ignores_depth && images.FindFrontShape( material ) is { } front )
			front_shapes.Add( front.Material, corners, front.Attributes );
		else if ( !ignores_depth && images.FindShape( material ) is { } shown )
		{
			if ( material is { IsParticle: true } )
				clouds.Add( shown, corners );
			else
				shapes.Add( shown, corners );
		}
	}

	public void DrawModel( in StageModel model )
	{
		if ( model.Entity == SequenceApi.GetViewModel( images.Lua ) )
		{
			var colour = model.Colour;
			ViewWeapon?.DrawByLua( new Color32( colour.Red, colour.Green, colour.Blue, colour.Alpha ), images.FindSurface( model.Material ) );
			return;
		}

		if ( model.Entity.ClassName == HANDS && images.Content.Models.Find( images.Lua.GetModel( model.Entity ) ) is null )
		{
			ViewWeapon?.DrawArms();
			return;
		}

		// a body shows itself
		if ( World?.Corpses.Find( model.Entity ) is not null )
			return;

		var view = World?.FindIndex( model.Entity.Index );

		// what is held shows in the hand, unless lua put it somewhere itself
		if ( view is null || view.IsDrawnByLua || view.IsMerged && (model.Entity.Kind != "Weapon" || model.Entity.Position is not null) )
		{
			models.Draw( model );
			return;
		}

		view.ShowByLua( true, model.Colour, images.FindSurface( model.Material ), model.Cut );
		changed.Add( view );
	}

	public void AddLight( in StageLight light )
	{
		lights.Add( light );
	}

	public void OutlineModel( LuaEntity entity, Paint colour, float width, bool ignores_depth )
	{
		var target = World?.FindIndex( entity.Index )?.GameObject ?? World?.Corpses.Find( entity )?.GameObject ?? models.FindHolder( entity );

		if ( target.IsValid() )
			outlines.Add( target, new Color32( colour.Red, colour.Green, colour.Blue, colour.Alpha ), width, ignores_depth );
	}

	public void HideModel( LuaEntity entity )
	{
		if ( entity == SequenceApi.GetViewModel( images.Lua ) )
		{
			ViewWeapon?.ResetLua();
			return;
		}

		if ( World?.FindIndex( entity.Index ) is not { } view )
			return;

		view.ShowByLua( false, default, null, null );
		changed.Add( view );
	}
}
