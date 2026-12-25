using System;

// a body that falls by itself, as gmod's clients simulate those of the dead too
public sealed class Corpse : Component
{
	private const float MAX_SPEED = 4000f;
	private const float MAX_FORCE = 1000000f;

	private WorldView world;
	private SkinnedModelRenderer renderer;
	private ModelPhysics physics;
	private BonePose pose;
	private StandInSkeleton skeleton;
	private ContentModel real;

	// what lua calls the body
	public LuaEntity Lua { get; set; }

	public SkinnedModelRenderer Renderer => renderer;

	// makes a body that lies the way someone stood when they died, or returns null if what they are cannot fall
	public static Corpse Create( WorldView world, EntityView dead, Vector3 velocity, Vector3 force, int struck )
	{
		if ( dead.Figure is not { } figure || (figure.Model.Physics?.Parts.Count ?? 0) < 2 )
			return null;

		var holder = new GameObject( world.GameObject, true, "corpse" );
		holder.WorldTransform = figure.WorldTransform;
		var corpse = holder.AddComponent<Corpse>();
		corpse.world = world;
		corpse.real = dead.Real;
		corpse.Dress( figure, dead );
		corpse.Fall( figure, velocity, force, struck );
		return corpse;
	}

	// looks like the one who died
	private void Dress( SkinnedModelRenderer figure, EntityView dead )
	{
		renderer = AddComponent<SkinnedModelRenderer>();
		renderer.CopyFrom( figure );
		renderer.UseAnimGraph = false;

		foreach ( var worn in figure.GameObject.GetComponentsInChildren<SkinnedModelRenderer>().Where( part => part.BoneMergeTarget == figure ) )
		{
			var part = new GameObject( GameObject, true, worn.GameObject.Name ).AddComponent<SkinnedModelRenderer>();
			part.CopyFrom( worn );
			part.BoneMergeTarget = renderer;
		}

		skeleton = real is null ? StandInSkeleton.FindOrUsual( dead.ModelName ) : null;
		pose = new BonePose( renderer ) { Map = skeleton is null ? null : BorrowedMotion.CreateMap( skeleton, renderer.Model ) };
	}

	// starts falling, thrown by what killed them
	private void Fall( SkinnedModelRenderer figure, Vector3 velocity, Vector3 force, int struck )
	{
		physics = AddComponent<ModelPhysics>( false );
		physics.Model = renderer.Model;
		physics.Renderer = renderer;
		physics.CopyBonesFrom( figure, true );
		physics.Enabled = true;

		foreach ( var body in physics.Bodies )
		{
			body.Component.Velocity = Limit( velocity, MAX_SPEED );
		}

		RagdollPush.ApplyBullet( physics, Limit( force, MAX_FORCE ), real?.Details.Solids.ElementAtOrDefault( struck ).Bone ?? 0 );
	}

	// returns something the server said, unless it is out of bounds
	private static Vector3 Limit( Vector3 value, float most )
	{
		return float.IsFinite( value.Length ) ? value.ClampLength( most ) : Vector3.Zero;
	}

	protected override void OnUpdate()
	{
		if ( Lua is null )
			return;

		if ( Lua.Source is null )
		{
			Lua.Position = WorldPosition;
			Lua.Angles = new System.Numerics.Vector3( WorldRotation.Pitch(), WorldRotation.Yaw(), WorldRotation.Roll() );
		}

		var is_shown = !EntityView.IsHiddenByEffects( Lua ) && !Lua.IsHidden;

		foreach ( var part in GetComponentsInChildren<SkinnedModelRenderer>( true ) )
		{
			part.Enabled = is_shown;
		}

		renderer.Tint = ScreenEffects.Unpack( EntityApi.GetColour( Lua ) );
		renderer.MaterialOverride = world.Images.FindSurface( Lua );
		real?.SetLook( renderer, world.Images, Lua );
	}

	// returns where one of the bones is in the world by gmod's name for it, or null if it has none like it
	public Transform? GetBone( string name )
	{
		return pose.GetPlace( name, skeleton );
	}

	public Transform? GetAttachment( string name )
	{
		return renderer.GetAttachment( name );
	}
}
