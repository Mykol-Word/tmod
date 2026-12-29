using System;

// the models lua draws that are not entities of the server
public sealed class StageModels
{
	private const int BONE_MERGE = 1;

	// one model on show, kept while lua goes on drawing it
	private sealed class Shown
	{
		public string Path { get; init; }
		public GameObject Holder { get; init; }

		// everything the model is made of, where the first is what the rest is worn on
		public IReadOnlyList<ModelRenderer> Parts { get; init; } = [];
		public ModelRenderer Renderer => Parts.FirstOrDefault();
		public StandInPerson Person { get; init; }
		public ContentModel Real { get; init; }
		public BonePose Pose { get; init; }
		public bool IsUsed { get; set; }
		public int Sequence { get; set; } = -1;
	}

	// the weapon in the player's own view, which hands are drawn on
	public ViewWeapon ViewWeapon { get; set; }

	private readonly GameObject root;
	private readonly ClientLua lua;
	private readonly ServerContent content;
	private readonly LuaImages images;
	private readonly Dictionary<(LuaEntity Entity, int Turn), Shown> shown = new();
	private readonly Dictionary<LuaEntity, int> turns = new();

	public StageModels( GameObject root, LuaImages images )
	{
		this.root = root;
		this.images = images;
		lua = images.Lua;
		content = images.Content;
	}

	// starts a new frame, in which nothing is drawn yet
	public void Reset()
	{
		turns.Clear();

		foreach ( var model in shown.Values )
		{
			model.IsUsed = false;
		}
	}

	// takes away what was not drawn since the last reset
	public void Finish()
	{
		foreach ( var (key, model) in shown.Where( pair => !pair.Value.IsUsed ).ToList() )
		{
			model.Holder.Destroy();
			shown.Remove( key );
		}
	}

	public void Draw( in StageModel model )
	{
		var path = lua.GetModel( model.Entity );

		if ( path.Length == 0 )
			return;

		var key = (model.Entity, turns.GetValueOrDefault( model.Entity ));
		turns[model.Entity] = key.Item2 + 1;

		// a server's model takes a while to be read
		var real = content.Models.Find( path );

		if ( !shown.TryGetValue( key, out var found ) || found.Path != path || found.Real != real )
		{
			found?.Holder.Destroy();
			shown[key] = found = Make( path, real );
		}

		found.IsUsed = true;
		found.Holder.WorldTransform = new Transform( model.Position, Rotation.From( model.Angles.X, model.Angles.Y, model.Angles.Z ), model.Scale ).ToWorld( GetRenderPlace( model.Entity ) );

		if ( lua.Entities.CallScript( model.Entity, "GetPlayerColor" ).Reference is LuaVector chosen )
			found.Person?.SetColour( chosen.Value );

		foreach ( var renderer in found.Parts )
		{
			renderer.Tint = (found.Person?.GetTint( renderer ) ?? Color.White) * new Color32( model.Colour.Red, model.Colour.Green, model.Colour.Blue, model.Colour.Alpha );
			renderer.RenderType = model.Entity.HasShadow ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
			renderer.MaterialOverride = images.FindSurface( model.Material );
		}

		if ( found.Real is not null )
			Dress( found, model );
		else
			found.Person?.Pose.Update( lua, model.Entity );

		foreach ( var renderer in found.Parts )
		{
			images.Cuts.Apply( renderer, model.Cut );
		}
	}

	// returns what lua moves, turns and stretches an entity's model by
	public static Transform GetRenderPlace( LuaEntity entity )
	{
		return entity.RenderMatrix is not { } matrix ? Transform.Zero : new Transform( matrix.Translation, Rotation.From( matrix.Angles.X, matrix.Angles.Y, matrix.Angles.Z ), (Vector3)matrix.Scale );
	}

	private Shown Make( string path, ContentModel real )
	{
		var holder = new GameObject( root, true, path );

		if ( real is null && StandInSkeleton.Find( path ) is not null )
		{
			var body = StandInPerson.AddBody( holder );
			body.Animation.Parameters.TrySet( "b_grounded", true );
			var person = new StandInPerson( body, path, 0 );
			return new Shown { Path = path, Holder = holder, Parts = holder.GetComponentsInChildren<ModelRenderer>().ToList(), Person = person };
		}

		if ( real is null )
			return new Shown { Path = path, Holder = holder, Parts = StandInProps.Show( holder, path, default ) is { } shape ? [shape] : [] };

		var renderer = real.Model.BoneCount > 0 ? holder.AddComponent<SkinnedModelRenderer>() : holder.AddComponent<ModelRenderer>();
		renderer.Model = real.Model;

		if ( renderer is SkinnedModelRenderer skinned )
			skinned.UseAnimGraph = false;

		return new Shown { Path = path, Holder = holder, Parts = [renderer], Real = real, Pose = renderer is SkinnedModelRenderer posed ? new BonePose( posed ) : null };
	}

	// follows the skin, parts and animation lua chose
	private void Dress( Shown model, in StageModel wanted )
	{
		var entity = wanted.Entity;
		model.Real.SetLook( model.Renderer, images, entity, wanted.Materials );

		if ( model.Renderer is not SkinnedModelRenderer skinned )
			return;

		skinned.BoneMergeTarget = ((int)EntityApi.GetNumber( entity, "m_fEffects" ) & BONE_MERGE) != 0 ? FindRenderer( EntityApi.GetParent( lua, entity ) ) : null;

		// a model that has the bones of another moves as that does
		if ( !skinned.BoneMergeTarget.IsValid() )
		{
			Animate( model, skinned, entity );
			model.Pose.Update( lua, entity );
		}
	}

	private static void Animate( Shown model, SkinnedModelRenderer skinned, LuaEntity entity )
	{
		var sequence = (int)EntityApi.GetNumber( entity, "m_nSequence" );

		if ( !skinned.SceneModel.IsValid() || !model.Real.Sequences.TryGetValue( sequence, out var found ) )
			return;

		if ( sequence != model.Sequence )
			skinned.Sequence.Name = found.Name;

		model.Sequence = sequence;

		// lua moves animations on by itself
		skinned.Sequence.PlaybackRate = 0;
		skinned.Sequence.TimeNormalized = (float)EntityApi.GetNumber( entity, "m_flCycle", false );
	}

	// returns where a bone of an entity only this client has is, which is where it rests while the model is not on show, or null
	public Transform? GetBone( LuaEntity entity, string name )
	{
		var model = shown.GetValueOrDefault( (entity, 0) );

		if ( model?.Person is { } person )
			return person.GetBone( name );

		return model?.Pose is { } pose ? pose.GetPlace( name ) : FindRest( entity, name );
	}

	public Transform? GetAttachment( LuaEntity entity, string name )
	{
		if ( content.Models.Find( lua.GetModel( entity ) ) is not null )
			return (shown.GetValueOrDefault( (entity, 0) )?.Renderer as SkinnedModelRenderer)?.GetAttachment( name );

		return StandInPerson.FindAttachment( name, bone => GetBone( entity, bone ), FindPlace( entity ).Rotation );
	}

	private Transform? FindRest( LuaEntity entity, string name )
	{
		var path = lua.GetModel( entity );
		var rest = content.Models.Find( path ) is { } real ? real.Model.Bones.GetBone( name )?.LocalTransform
			: StandInSkeleton.Find( path ) is { } skeleton ? StandInPerson.FindRest( skeleton, name )
			: null;

		return rest is { } local ? FindPlace( entity ).ToWorld( local ) : null;
	}

	private Transform FindPlace( LuaEntity entity )
	{
		var (position, angles) = lua.GetPlace( entity );
		return new Transform( position, Rotation.From( angles.X, angles.Y, angles.Z ) );
	}

	// returns what holds the model of an entity only this client has, or null if it is not on show
	public GameObject FindHolder( LuaEntity entity )
	{
		return shown.GetValueOrDefault( (entity, 0) )?.Holder;
	}

	// returns what shows an entity's body, or null if nothing with bones does
	private SkinnedModelRenderer FindRenderer( LuaEntity entity )
	{
		if ( entity == SequenceApi.GetViewModel( lua ) )
			return ViewWeapon?.Real?.Renderer;

		return (entity.Source is null ? shown.GetValueOrDefault( (entity, 0) )?.Renderer : images.World?.FindIndex( entity.Index )?.Renderer) as SkinnedModelRenderer;
	}
}
