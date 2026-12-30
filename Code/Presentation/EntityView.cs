using System;

// shows one networked entity in the scene
public sealed class EntityView : Component
{
	private const string SHOWS_SHADOWS = "r_shadows";
	private const int EFFECT_BONE_MERGE = 1;
	private const int EFFECT_NO_DRAW = 32;
	private const int BECOMES_RAGDOLL = 23;
	private const string FALLS = "m_vecRagdollOrigin";
	private const float CHARACTER_HEIGHT = 56f;
	private const float SEATED_EYES = 48.5f;
	private const int MAX_PARENTS = 8;
	private const int NOT_SOLID_FLAG = 4;
	private const int PHYSICS_SOLID = 6;

	// what is there without the player's own eyes seeing it
	public const string DRIVER_EYES = "vehicle_driver_eyes";
	public const string UNSEEN = "unseen";

	// collision groups players do not pass through: anything ordinary, vehicles, players and npcs
	private static readonly int[] BLOCKING_GROUPS = { 0, 4, 5, 6, 7, 8, 9, 17, 18, 19, 20 };

	private readonly EntityMotion motion = new();
	private GameObject body;
	private ModelRenderer renderer;
	private string shown_model = "";
	private ContentModel real;
	private BonePose pose;

	// moves the shipped creature shown for this, or null
	private CreatureMotion creature;

	// how the entity lies if it is a body, and what gmod calls the bones of one that a person stands in for
	private readonly RagdollView ragdoll = new();
	private StandInSkeleton skeleton;
	private int shown_sequence;
	private readonly AnimationEvents events = new();
	private float shown_cycle;
	private BBox shown_bounds;
	private Transform shaped_at;
	private ContentModel shaped_as;
	private BBox shaped_bounds;
	private List<ConvexShape> shapes;
	private int lua_frame = -1;
	private bool is_kept_hidden;
	private Color? lua_tint;
	private Material lua_material;
	private StageCut? lua_cut;
	private bool has_fallen;

	// how a window broke, or null if this is none or whole
	private GlassPane pane;

	// how many frames something at rest is left alone for before it is looked at again
	private const int REST_FRAMES = 32;

	// how many frames go by before what is out of sight is posed again
	private const int UNSEEN_FRAMES = 4;

	// how long the bones of a body nobody sees keep moving after a script asked where they are
	private const float ASKED_SECONDS = 1;

	private Entity entity;
	private LuaEntity lua;
	private int shown_version = -1;
	private int added_version = -1;
	private int told_version = -1;
	private bool is_told_attached;
	private bool can_rest;

	// where its sounds come from in its own space, which is the middle for parts of the map, as those often have no place of their own
	public Vector3 SoundPlace => GetBrushModel() is null ? Vector3.Zero : GetBounds().Center;

	public Entity Entity
	{
		get => entity;
		set
		{
			entity = value;
			IsViewModel = entity.Class.FindSlot( "m_nViewModelIndex" ) >= 0;
			IsPlayer = entity.Class.FindSlot( "m_angEyeAngles[0]" ) >= 0;
			IsRagdoll = RagdollView.Fits( entity );
		}
	}

	public WorldView World { get; set; }

	// what shows the entity's model, if that is one thing
	public ModelRenderer Renderer => renderer;

	// true while lua draws the entity in its own way instead of having it seen
	public bool IsReplacedByLua => IsKeptHidden;

	// true while this only shows as part of what it is on, like a weapon in a hand
	public bool IsMerged => ((int)EntityApi.GetNumber( Lua, "m_fEffects" ) & EFFECT_BONE_MERGE) != 0;

	// true once lua drew the entity's model in this frame
	public bool IsDrawnByLua => lua_frame == World.Lua.FrameNumber && !is_kept_hidden;

	// the person shown for this entity, or null if it is not one
	public CharacterView Character { get; private set; }

	// what shows the entity if it has bones, or null
	public SkinnedModelRenderer Figure => renderer as SkinnedModelRenderer ?? Character?.Renderer;

	// the body of a dead player, which this then is, or null
	public Corpse Corpse { get; private set; }

	public string ModelName => shown_model;
	public BBox Bounds => GetBounds();

	// the model the server gave for this entity, or null if something shipped is shown
	public ContentModel Real => real;

	// how far the corners of the entity's box are from its middle
	public float Size => GetBounds().Size.Length / 2;

	public Vector3 Velocity => motion.Velocity;
	public bool IsLocal => Entity.Index == World.Client.PlayerIndex;

	// true if traces can hit this
	public bool IsSolid => Entity.IsVisible && Entity.GetInt( "m_nSolidType" ) != 0 && (Entity.GetInt( "m_usSolidFlags" ) & NOT_SOLID_FLAG) == 0;

	// true if the player cannot walk through this
	public bool BlocksPlayers => !IsLocal && IsSolid && BLOCKING_GROUPS.Contains( Entity.GetInt( "m_CollisionGroup" ) );

	// true for the arms and weapon only their owner sees
	private bool IsViewModel { get; set; }

	// true if it moves along with another entity
	private bool IsAttached => Entity.GetIndex( Entity.GetInt( "moveparent" ) ) > 0;

	// true if the server moves its parts one by one
	private bool IsRagdoll { get; set; }

	// true since nothing about it could look different in the last frame than in the one before
	public bool IsAtRest { get; private set; }

	// where it is shown until it is next refreshed, once someone asked, with its pitch, yaw and roll
	public (System.Numerics.Vector3 Position, System.Numerics.Vector3 Angles)? ShownPlace { get; set; }

	// true if this moves and looks like a person
	public bool IsPlayer { get; private set; }

	// the vehicle a player sits in, or null
	public EntityView Seat => IsPlayer ? World.Find( Entity.GetInt( "m_hVehicle" ) ) : null;

	// true for the body the player looks out of, and for those of the dead, which lie elsewhere
	private bool IsUnseen => IsLocal && !World.ShowsPlayer || World.Watched == this || IsPlayer && Entity.GetInt( "m_lifeState" ) != 0;

	private RealTimeSince since_asked = ASKED_SECONDS;

	// true while there is no use in moving the bones, as they are neither seen nor asked for
	private bool IsIdle => IsUnseen && since_asked >= ASKED_SECONDS;

	// what lua holds and changed of the entity
	private LuaEntity Lua => lua ??= World.Lua.Entities.Find( Entity );

	// lua draws after this is refreshed, so what it did last frame still stands
	private bool WasDrawnByLua => World.Lua.FrameNumber - lua_frame <= 1;
	private bool IsKeptHidden => WasDrawnByLua && is_kept_hidden;
	private bool IsCharacter => IsPlayer || Entity.Class.FindSlot( "m_bPerformAvoidance" ) >= 0 && GetBounds().Size.z >= CHARACTER_HEIGHT && StandInBodies.Find( ModelName ) is null;

	// takes in the latest snapshot, which describes a point in server time
	public void AddSnapshot( double time )
	{
		if ( !Entity.IsVisible )
		{
			motion.Clear();
			added_version = -1;
			return;
		}

		if ( added_version == Entity.Version && motion.IsStill && !IsRagdoll )
		{
			motion.Extend( time );
			return;
		}

		added_version = Entity.Version;
		Fall();
		var angles = Entity.GetVector( "m_angRotation" );
		var rotation = IsPlayer ? Rotation.FromYaw( Entity.GetFloat( "m_angEyeAngles[1]" ) ) : Rotation.From( angles.X, angles.Y, angles.Z );
		motion.Add( time, Entity.GetVector( "m_vecOrigin" ), rotation );

		if ( IsRagdoll )
			ragdoll.AddSnapshot( time, Entity );
	}

	// becomes a body once the server says so
	private void Fall()
	{
		var falls = Entity.Class.FindSlot( FALLS ) >= 0 || Entity.GetInt( "m_nRenderFX" ) == BECOMES_RAGDOLL;

		if ( !falls )
			has_fallen = false;

		if ( !falls || has_fallen )
			return;

		has_fallen = true;

		if ( Entity.Class.FindSlot( FALLS ) < 0 )
		{
			World.Corpses.Add( this );
			return;
		}

		if ( World.Find( Entity.GetInt( "m_hPlayer" ) ) is not { } dead )
			return;

		Corpse = Corpse.Create( World, dead, Entity.GetVector( "m_vecRagdollVelocity" ), Entity.GetVector( "m_vecForce" ), Entity.GetInt( "m_nForceBone" ) );

		if ( Corpse is null )
			return;

		Corpse.Lua = Lua;
		World.Corpses.Tell( dead.Lua, Corpse );
	}

	protected override void OnDestroy()
	{
		if ( Corpse.IsValid() )
			Corpse.DestroyGameObject();
	}

	// returns where the entity is in the world at a point in server time
	public Transform GetTransform( double time, int depth = 0 )
	{
		if ( Corpse is not null )
			return Corpse.WorldTransform;

		var local = motion.Get( time );
		var parent = World.Find( Entity.GetInt( "moveparent" ) );

		// a malicious server could make entities each other's parents
		if ( parent is null || depth > MAX_PARENTS )
			return local;

		return parent.GetTransform( time, depth + 1 ).ToWorld( local );
	}

	// shortens the path of a box, given by its middle and half its size, if this is in the way
	public void Clip( ref MoveTrace trace, System.Numerics.Vector3 start, System.Numerics.Vector3 end, System.Numerics.Vector3 half, System.Numerics.Vector3 low, System.Numerics.Vector3 high )
	{
		var place = GetTransform( double.MaxValue );

		if ( GetBrushModel() is { } index )
		{
			var before = trace.Fraction;
			World.Map.Collision.ClipModel( ref trace, place.PointToLocal( start ), place.PointToLocal( end ), half, index );

			if ( trace.Fraction < before )
				trace.Normal = place.Rotation * trace.Normal;

			return;
		}

		foreach ( var shape in GetShapes( place ) )
		{
			if ( shape.Overlaps( low, high ) )
				shape.Clip( ref trace, start, end, half );
		}
	}

	// keeps a grid up to date with where the entity can be hit, in a box it fits in however it is turned
	public void TellReach( BoxGrid<EntityView> solids )
	{
		if ( told_version == Entity.Version && motion.IsStill && !is_told_attached )
			return;

		told_version = Entity.Version;
		is_told_attached = IsAttached;

		if ( !IsSolid )
		{
			solids.Remove( this );
			return;
		}

		var bounds = GetBounds();
		var middle = GetTransform( double.MaxValue ).PointToWorld( bounds.Center );
		solids.Move( this, middle - bounds.Size.Length, middle + bounds.Size.Length );
	}

	// returns where one of the model's bones is in the world, or null if it has none by that name
	public Transform? GetBone( string name )
	{
		since_asked = 0;

		if ( Corpse is not null )
			return Corpse.GetBone( name );

		return Character is not null ? Character.GetBone( name ) : pose?.GetPlace( name, skeleton );
	}

	// returns where one of the model's attachments is in the world, or null if it has none by that name
	public Transform? GetAttachment( string name )
	{
		since_asked = 0;

		if ( Corpse is not null )
			return Corpse.GetAttachment( name );

		if ( Character is not null )
			return Character.GetAttachment( name );

		if ( real is null && name == DRIVER_EYES )
			return StandInProps.GetSeat( ModelName ) is { } seat ? WorldTransform.ToWorld( seat ) : null;

		return renderer is SkinnedModelRenderer skinned ? skinned.GetAttachment( name ) : null;
	}

	// returns the solid parts where they are now, or the entity's box if its model has none here
	private List<ConvexShape> GetShapes( Transform place )
	{
		var bounds = GetBounds();

		if ( shapes is not null && place == shaped_at && real == shaped_as && bounds == shaped_bounds )
			return shapes;

		shaped_at = place;
		shaped_as = real;
		shaped_bounds = bounds;
		var scale = Entity.GetFloat( "m_flModelScale" ) is > 0 and var size ? size : 1;
		var rotation = IsCharacter ? Rotation.Identity : place.Rotation;

		return shapes = real is { Hulls.Count: > 0 }
			? real.Hulls.Select( hull => ConvexShape.FromHull( hull.Corners, hull.Triangles, place.Position, rotation, scale ) ).ToList()
			: [Entity.GetInt( "m_nSolidType" ) == PHYSICS_SOLID ? ConvexShape.FromModelBox( bounds.Mins, bounds.Maxs, place.Position, rotation ) : ConvexShape.FromBox( bounds.Mins, bounds.Maxs, place.Position, rotation )];
	}

	// returns the number of the map's moving part this is, or null if it is not one
	private int? GetBrushModel()
	{
		var model = World.Client.GetModelName( Entity );
		return model.StartsWith( '*' ) && int.TryParse( model.AsSpan( 1 ), out var index ) && World.Map.GetBrushModel( index ) is not null ? index : null;
	}

	// shows or hides the entity's model for this frame, in lua's own colour and material and with what lua cuts off
	public void ShowByLua( bool is_shown, Paint colour, Material material, StageCut? cut )
	{
		lua_frame = World.Lua.FrameNumber;
		is_kept_hidden = !is_shown;
		lua_tint = is_shown ? new Color32( colour.Red, colour.Green, colour.Blue, colour.Alpha ) : null;
		lua_material = material;
		lua_cut = cut;
	}

	// takes in what lua decided about the entity's model, once it is done with the frame
	public void FinishLua()
	{
		if ( body.IsValid() )
			body.Enabled = IsShown() && !is_kept_hidden && !IsIdle;

		if ( renderer.IsValid() )
			SetSurface( renderer );
	}

	// moves and redraws the entity for a point in server time
	public void Refresh( double time )
	{
		IsAtRest = can_rest && shown_version == Entity.Version && !Lua.IsChanged && !WasDrawnByLua && (!Entity.IsVisible || motion.IsAtRest( time ));

		if ( IsAtRest && (World.Lua.FrameNumber + Entity.Index) % REST_FRAMES != 0 )
			return;

		shown_version = Entity.Version;
		ShownPlace = null;
		can_rest = Show( time ) && CanRest();
	}

	// returns true if only the server or lua can change how this looks from now on
	private bool CanRest()
	{
		if ( Lua.IsChanged || WasDrawnByLua )
			return false;

		// what is not seen, like the weapons someone carries, need not follow anything
		if ( !IsShown() )
			return true;

		var moves = IsPlayer || IsRagdoll || creature?.IsMoving == true || Character is not null || Corpse is not null || IsAttached;
		return !moves && pose?.IsPosed != true && real is not { Coloured.Count: > 0 };
	}

	// moves the entity and redraws it, returning false if that waits as nobody sees it
	private bool Show( double time )
	{
		var is_shown = IsShown();

		var last_body = body;

		if ( is_shown )
			UpdateModel();

		if ( body.IsValid() )
			body.Enabled = is_shown && !IsKeptHidden && !IsIdle;

		if ( !is_shown )
			return true;

		if ( body.IsValid() )
			body.Tags.Set( UNSEEN, IsUnseen );

		WorldTransform = GetTransform( time );

		// whoever sits has their eyes where the seat wants them and only turns their head
		if ( Seat?.GetAttachment( DRIVER_EYES ) is { } eyes )
			WorldTransform = new Transform( eyes.Position - eyes.Rotation.Up * SEATED_EYES, eyes.Rotation );

		if ( Lua.Position is { } position )
			WorldPosition = position;

		if ( Lua.Angles is { } angles )
			WorldRotation = Rotation.From( angles.X, angles.Y, angles.Z );

		if ( body == last_body && (World.Lua.FrameNumber + Entity.Index) % UNSEEN_FRAMES != 0 && (IsIdle || !World.IsWatched( WorldPosition, shown_bounds.Size.Length )) )
			return false;

		if ( real is not null )
			UpdateReal();

		if ( renderer.IsValid() )
			SetSurface( renderer );

		UpdatePose( time );
		creature?.Update( WorldRotation.Inverse * Velocity, Time.Delta );

		// what lua hides has nothing to animate
		if ( IsKeptHidden )
			return true;

		if ( IsIdle )
			Character?.UpdatePose( this );
		else
			Character?.Refresh( this );

		return true;
	}

	// returns whether there is anything to see of this entity right now
	private bool IsShown()
	{
		if ( IsViewModel || !Entity.IsVisible || has_fallen )
			return false;

		if ( Lua.IsHidden )
			return false;

		return !IsHiddenByEffects( Lua );
	}

	// returns true if an entity's flags say not to draw it, or only as part of another
	public static bool IsHiddenByEffects( LuaEntity entity )
	{
		return ((int)EntityApi.GetNumber( entity, "m_fEffects" ) & (EFFECT_NO_DRAW | EFFECT_BONE_MERGE)) != 0;
	}

	// rebuilds the body if the entity has changed shape
	private void UpdateModel()
	{
		var model = World.Lua.GetModel( Lua );
		var bounds = GetBounds();

		var found = model.EndsWith( ".mdl", StringComparison.OrdinalIgnoreCase ) ? World.Content.Models.Find( model ) : null;

		// people move with animations that servers do not send, so theirs have to be borrowed
		if ( IsCharacter && found is not null && !found.IsPerson )
			found = null;

		// gmod's own weapons look the same on the ground as in a hand
		if ( found is { Sequences.Count: 0 } && Entity.Class.FindSlot( "m_hOwner" ) >= 0 && StandIn.ForWeapon( World.Client.GetClassName( Entity ), model ) is not null && World.Lua.StockWeapons.ContainsKey( World.Client.GetClassName( Entity ) ) )
			found = null;

		// a creature that cannot move is worse than another that can
		if ( found is { Sequences.Count: 0 } && !IsRagdoll && StandInBodies.Find( model ) is not null )
			found = null;

		var broken = ReadPane();

		// only what stands in for a prop is made to fit the box around it
		if ( model == shown_model && (bounds == shown_bounds || found is not null || IsRagdoll || IsCharacter) && found == real && broken == pane )
			return;

		pane = broken;

		real = found;
		shown_model = model;
		shown_bounds = bounds;
		body?.Destroy();
		body = null;
		renderer = null;
		Character = null;
		pose = null;
		creature = null;
		skeleton = null;

		if ( GetBrushModel() is { } index )
			ShowModel<MapRenderer>( pane is null ? World.Map.GetBrushModel( index ) : World.Map.GetBrokenPane( index, pane ), global::Transform.Zero );
		else if ( real is not null )
			ShowReal();
		else if ( model.EndsWith( ".mdl", StringComparison.OrdinalIgnoreCase ) )
			ShowStandIn( model, bounds );
	}

	// returns how the entity broke if it is a window, or null if it did not
	private GlassPane ReadPane()
	{
		if ( Entity.Class.FindSlot( "m_nNumWide" ) < 0 || Entity.GetInt( "m_bIsBroken" ) == 0 )
			return null;

		var (wide, high) = (Entity.GetInt( "m_nNumWide" ).Clamp( 0, GlassPane.MOST ), Entity.GetInt( "m_nNumHigh" ).Clamp( 0, GlassPane.MOST ));
		var panels = string.Concat( Enumerable.Range( 0, wide * high ).Select( i => Entity.GetInt( $"m_RawPanelBitVec.{i:000}" ) ) );
		return new GlassPane( wide, high, Entity.GetFloat( "m_flPanelWidth" ), Entity.GetFloat( "m_flPanelHeight" ), Entity.GetVector( "m_vNormal" ), Entity.GetVector( "m_vCorner" ) - Entity.GetVector( "m_vecOrigin" ), panels );
	}

	// shows the model the server gave
	private void ShowReal()
	{
		body = new GameObject( GameObject, true, "body" );
		renderer = real.Model.BoneCount > 0 ? body.AddComponent<SkinnedModelRenderer>() : body.AddComponent<ModelRenderer>();
		renderer.Model = real.Model;

		shown_sequence = -1;

		if ( renderer is not SkinnedModelRenderer skinned )
			return;

		skinned.UseAnimGraph = false;

		if ( IsCharacter )
			ShowCharacter( skinned );
		else
			pose = new BonePose( skinned );
	}

	// shows a person, who moves the given model if there is one
	private void ShowCharacter( SkinnedModelRenderer model )
	{
		var person = new GameObject( body, true, "person" );
		Character = new CharacterView( person, World, Entity.Index, shown_model, model );
	}

	// puts the bones where the server's physics or lua want them
	private void UpdatePose( double time )
	{
		if ( pose is null )
			return;

		if ( !IsRagdoll || World.Lua.FindModel( Lua ) is not { Details.Solids.Count: > 1 } model )
		{
			pose.Update( World.Lua, Lua );
			return;
		}

		ragdoll.Pose( pose, model.Details.Solids, body.WorldTransform, time );
		pose.Finish( World.Lua, Lua );
	}

	// follows the entity's skin, body groups, size and animation
	private void UpdateReal()
	{
		var scale = (float)EntityApi.GetNumber( Lua, "m_flModelScale", false, 1 );
		body.LocalTransform = global::Transform.Zero.WithScale( scale > 0 ? scale : 1 ).ToWorld( StageModels.GetRenderPlace( Lua ) );
		real.SetLook( renderer, World.Images, Lua );

		// what is hidden has nothing to play animations on
		if ( Character is null && renderer is SkinnedModelRenderer { SceneModel: not null } skinned && real.Sequences.TryGetValue( Entity.GetInt( "m_nSequence" ), out var sequence ) )
		{
			Animate( skinned.Sequence, sequence.Name );
			events.Follow( World.Lua, Lua, Lua, shown_sequence, sequence, sequence.Events.Count > 0 ? skinned.Sequence.TimeNormalized : 0 );
		}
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
			ShowCharacter( null );
			return;
		}

		if ( IsRagdoll && StandInSkeleton.Find( path ) is { } found )
		{
			ShowBody( path, found );
			return;
		}

		if ( Entity.Class.FindSlot( "m_hOwner" ) >= 0 && StandIn.ForWeapon( World.Client.GetClassName( Entity ), path ) is { } weapon )
		{
			ShowModel<ModelRenderer>( weapon.WorldModel, global::Transform.Zero );
			return;
		}

		renderer = StandInProps.Show( GameObject, path, bounds );
		body = renderer?.GameObject;

		if ( renderer is SkinnedModelRenderer skinned && StandInBodies.Find( path ) is { } known && skinned.Model == known.Model )
			creature = new CreatureMotion( known, skinned );
	}

	// shows one of s&box's people lying as one of gmod's does
	private void ShowBody( string path, StandInSkeleton found )
	{
		skeleton = found;
		body = new GameObject( GameObject, true, "body" );
		var person = body.AddComponent<SkinnedModelRenderer>();
		person.Model = Model.Load( StandInPerson.MODEL );
		person.UseAnimGraph = false;
		Dresser.GetOrCreate( person ).Apply( Outfits.Create( path, Entity.Index ) );
		pose = new BonePose( person ) { Map = BorrowedMotion.CreateMap( found, person.Model ) };
	}

	// shows a model at a place relative to the entity
	private void ShowModel<T>( Model model, Transform local ) where T : ModelRenderer, new()
	{
		if ( model is null )
			return;

		body = new GameObject( GameObject, true, "body" );
		body.LocalTransform = local;
		renderer = body.AddComponent<T>();
		renderer.Model = model;
	}

	// returns the entity's collision box in its own space
	private BBox GetBounds()
	{
		return new BBox( Entity.GetVector( "m_vecMins" ), Entity.GetVector( "m_vecMaxs" ) );
	}

	// gives the entity's model its colour and the material that covers it, if any
	private void SetSurface( ModelRenderer target )
	{
		var is_recent = WasDrawnByLua;
		target.Tint = is_recent && lua_tint is { } tint ? tint : ScreenEffects.Unpack( EntityApi.GetColour( Lua ) );
		target.RenderType = Lua.HasShadow && World.Lua.ConVars.GetNumber( SHOWS_SHADOWS ) != 0 ? ModelRenderer.ShadowRenderType.On : ModelRenderer.ShadowRenderType.Off;
		target.MaterialOverride = is_recent ? lua_material : World.Images.FindSurface( Lua );
		World.Images.Cuts.Apply( target, is_recent ? lua_cut : Lua.IsCut ? Lua.Cut : null );
	}
}
