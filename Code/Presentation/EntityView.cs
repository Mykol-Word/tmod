using System;

// shows one networked entity in the scene
public sealed class EntityView : Component
{
	private const int EFFECT_BONE_MERGE = 1;
	private const int EFFECT_NO_DRAW = 32;
	private const float CHARACTER_HEIGHT = 56f;
	private const int MAX_PARENTS = 8;

	private readonly EntityMotion motion = new();
	private GameObject body;
	private ModelRenderer renderer;
	private string shown_model = "";
	private ContentModel real;
	private int shown_sequence;
	private float shown_cycle;
	private BBox shown_bounds;

	public Entity Entity { get; set; }
	public WorldView World { get; set; }

	// the person shown for this entity, or null if it is not one
	public CharacterView Character { get; private set; }

	public Vector3 Velocity => motion.Velocity;
	public bool IsLocal => Entity.Index == World.Client.PlayerIndex;

	// true for the arms and weapon only their owner sees
	private bool IsViewModel => Entity.Class.FindSlot( "m_nViewModelIndex" ) >= 0;

	// true if this moves and looks like a person
	private bool IsPlayer => Entity.Class.FindSlot( "m_angEyeAngles[0]" ) >= 0;
	private bool IsCharacter => IsPlayer || Entity.Class.FindSlot( "m_bPerformAvoidance" ) >= 0 && GetBounds().Size.z >= CHARACTER_HEIGHT;

	// takes in the latest snapshot, which describes a point in server time
	public void AddSnapshot( double time )
	{
		if ( !Entity.IsVisible )
		{
			motion.Clear();
			return;
		}

		var angles = Entity.GetVector( "m_angRotation" );
		var rotation = IsPlayer ? Rotation.FromYaw( Entity.GetFloat( "m_angEyeAngles[1]" ) ) : Rotation.From( angles.X, angles.Y, angles.Z );
		motion.Add( time, Entity.GetVector( "m_vecOrigin" ), rotation );
	}

	// returns where the entity is in the world at a point in server time
	public Transform GetTransform( double time, int depth = 0 )
	{
		var local = motion.Get( time );
		var parent = World.Find( Entity.GetInt( "moveparent" ) );

		// a malicious server could make entities each other's parents
		if ( parent is null || depth > MAX_PARENTS )
			return local;

		return parent.GetTransform( time, depth + 1 ).ToWorld( local );
	}

	// moves and redraws the entity for a point in server time
	public void Refresh( double time )
	{
		var is_shown = IsShown();

		if ( is_shown )
			UpdateModel();

		if ( body.IsValid() )
			body.Enabled = is_shown;

		if ( !is_shown )
			return;

		WorldTransform = GetTransform( time );

		if ( renderer.IsValid() )
			renderer.Tint = GetTint();

		if ( real is not null )
			UpdateReal();

		Character?.Refresh( this );
	}

	// returns whether there is anything to see of this entity right now
	private bool IsShown()
	{
		if ( IsLocal || IsViewModel || !Entity.IsVisible )
			return false;

		if ( (Entity.GetInt( "m_fEffects" ) & (EFFECT_NO_DRAW | EFFECT_BONE_MERGE)) != 0 )
			return false;

		return !IsPlayer || Entity.GetInt( "m_lifeState" ) == 0;
	}

	// rebuilds the body if the entity has changed shape
	private void UpdateModel()
	{
		var model = World.Client.GetModelName( Entity );
		var bounds = GetBounds();

		// people move with animations that servers do not send
		var found = model.EndsWith( ".mdl", StringComparison.OrdinalIgnoreCase ) && !IsCharacter ? World.Content.Models.Find( model ) : null;

		if ( model == shown_model && bounds == shown_bounds && found == real )
			return;

		real = found;
		shown_model = model;
		shown_bounds = bounds;
		body?.Destroy();
		body = null;
		renderer = null;
		Character = null;

		if ( model.StartsWith( '*' ) && int.TryParse( model.AsSpan( 1 ), out var index ) )
			ShowModel( World.Map.GetBrushModel( index ), global::Transform.Zero );
		else if ( real is not null )
			ShowReal();
		else if ( model.EndsWith( ".mdl", StringComparison.OrdinalIgnoreCase ) )
			ShowStandIn( model, bounds );
	}

	// shows the model the server gave
	private void ShowReal()
	{
		body = new GameObject( GameObject, true, "body" );
		renderer = real.Model.BoneCount > 0 ? body.AddComponent<SkinnedModelRenderer>() : body.AddComponent<ModelRenderer>();
		renderer.Model = real.Model;

		shown_sequence = -1;

		if ( renderer is SkinnedModelRenderer skinned )
			skinned.UseAnimGraph = false;
	}

	// follows the entity's skin, body groups, size and animation
	private void UpdateReal()
	{
		var scale = Entity.GetFloat( "m_flModelScale" );
		body.LocalScale = scale > 0 ? scale : 1;
		renderer.MaterialGroup = Entity.GetInt( "m_nSkin" ) is > 0 and var skin && skin < real.Model.MaterialGroupCount ? real.Model.GetMaterialGroupName( skin ) : null;
		real.SetBody( renderer, Entity.GetInt( "m_nBody" ) );

		if ( renderer is SkinnedModelRenderer skinned && real.Sequences.TryGetValue( Entity.GetInt( "m_nSequence" ), out var name ) )
			Animate( skinned.Sequence, name );
	}

	// plays the entity's animation from where the server last said it was
	private void Animate( SkinnedModelRenderer.SequenceAccessor sequence, string name )
	{
		var index = Entity.GetInt( "m_nSequence" );
		var cycle = Entity.GetFloat( "m_flCycle" );
		sequence.PlaybackRate = Entity.GetFloat( "m_flPlaybackRate" );

		if ( index == shown_sequence && cycle == shown_cycle )
			return;

		shown_sequence = index;
		shown_cycle = cycle;
		sequence.Name = name;
		sequence.TimeNormalized = cycle;
	}

	// shows something shipped that resembles the entity
	private void ShowStandIn( string path, BBox bounds )
	{
		if ( IsCharacter )
		{
			body = new GameObject( GameObject, true, "body" );
			Character = new CharacterView( body, World, Entity.Index );
			return;
		}

		if ( Entity.Class.FindSlot( "m_hOwner" ) >= 0 && StandIn.ForWeapon( World.Client.GetClassName( Entity ) ) is { } weapon )
		{
			ShowModel( weapon.WorldModel, global::Transform.Zero );
			return;
		}

		var model = StandIn.ForProp( path );
		ShowModel( model, StandIn.Fit( model, bounds ) );
	}

	// shows a model at a place relative to the entity
	private void ShowModel( Model model, Transform local )
	{
		if ( model is null )
			return;

		body = new GameObject( GameObject, true, "body" );
		body.LocalTransform = local;
		renderer = body.AddComponent<ModelRenderer>();
		renderer.Model = model;
	}

	// returns the entity's collision box in its own space
	private BBox GetBounds()
	{
		return new BBox( Entity.GetVector( "m_vecMins" ), Entity.GetVector( "m_vecMaxs" ) );
	}

	// returns the colour and opacity the server gives the entity
	private Color GetTint()
	{
		var packed = (uint)Entity.GetInt( "m_clrRender" );
		return new Color32( (byte)packed, (byte)(packed >> 8), (byte)(packed >> 16), (byte)(packed >> 24) );
	}
}
