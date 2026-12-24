using System;
using Sandbox.Animation;

// shows the player's own weapon and arms the way sandbox mode does, over everything so that walls never cut into them
public sealed class ViewWeapon : Component
{
	private const string ARMS = "weapons/shared/first_person/v_first_person_arms_human.vmdl";
	private const string MUZZLE = "muzzle";
	private const string ROOT_BONE = "weapon_root";
	private const string CAMERA_BONE = "camera";
	private const float CAMERA_BONE_SHARE = 0.5f;
	private const float SCREEN_RATIO = 9f / 16f;
	private const int FLAG_ON_GROUND = 1;
	private const int MOVE_WALK = 2;

	private readonly ViewModelMotion motion = new();
	private SkinnedModelRenderer weapon;
	private SkinnedModelRenderer arms;
	private string shown = "";
	private float last_attack;
	private float view_fov;

	public PlayerControl Player { get; set; }

	protected override void OnStart()
	{
		weapon = AddRenderer( "weapon" );
		weapon.CreateAttachments = true;
		arms = AddRenderer( "arms" );
		arms.Model = Model.Load( ARMS );
		arms.BoneMergeTarget = weapon;
	}

	// moves the weapon to where the camera is now and animates what it is doing
	public void Refresh( Vector3 velocity )
	{
		var entity = Player.IsAlive && !Player.IsSeated ? Player.Weapon : null;
		var name = entity is null ? "" : Player.Client.GetClassName( entity );

		if ( name != shown )
			Show( name, entity );

		weapon.Enabled = weapon.Model is not null;
		arms.Enabled = weapon.Enabled;

		if ( !weapon.Enabled )
			return;

		Animate( entity );
		Place( velocity );
	}

	// returns where the barrel ends, or the camera if there is no barrel to see
	public Transform GetMuzzle()
	{
		return weapon.Enabled && weapon.GetAttachmentObject( MUZZLE ) is { } muzzle ? muzzle.WorldTransform : Scene.Camera.WorldTransform;
	}

	// changes which weapon is held
	private void Show( string name, Entity entity )
	{
		var stand_in = StandIn.ForWeapon( name );
		shown = name;

		// a graph only fits the model it was made for
		weapon.Animation.Graph = null;
		weapon.Model = stand_in?.ViewModel;
		view_fov = stand_in?.ViewFov ?? 0;
		weapon.Animation.Graph = stand_in is null ? null : Graph.Load( stand_in.GraphPath );
		weapon.Animation.Parameters.TryTrigger( "b_deploy" );
		last_attack = entity?.GetFloat( "m_flNextPrimaryAttack" ) ?? 0;
	}

	// puts the weapon in front of the camera, following the player's steps, jumps and turns
	private void Place( Vector3 velocity )
	{
		var view = Scene.Camera.WorldTransform;
		var rotation = view.Rotation;
		var position = view.Position + motion.GetSway( rotation );
		ApplyMovement( velocity, view.Rotation, ref position, ref rotation );
		WorldTransform = new Transform( position, rotation );

		// the animation moves the camera around the weapon, not the weapon with it
		if ( weapon.TryGetBoneTransformLocal( CAMERA_BONE, out var bone ) )
		{
			Scene.Camera.WorldPosition = view.Position + view.Rotation * bone.Position * CAMERA_BONE_SHARE;
			Scene.Camera.WorldRotation = view.Rotation * (bone.Rotation * CAMERA_BONE_SHARE);
		}

		// squeezed along the view, so that it looks the same at any field of view
		var camera = Scene.Camera.WorldTransform;
		var depth = MathF.Tan( view_fov.DegreeToRadian() / 2 ) * SCREEN_RATIO / MathF.Tan( Scene.Camera.FieldOfView.DegreeToRadian() / 2 );
		WorldTransform = camera.WithScale( new Vector3( depth, 1, 1 ) ).ToWorld( camera.ToLocal( WorldTransform ) );
	}

	// adds the bob of each step and the dip of jumps and landings, as in sandbox mode's ViewModel.Movement.cs
	private void ApplyMovement( Vector3 velocity, Rotation look, ref Vector3 position, ref Rotation rotation )
	{
		var player = Player.Client.Player;
		var is_on_ground = (player.GetInt( "m_fFlags" ) & FLAG_ON_GROUND) != 0;
		var (vertical, lateral) = motion.GetBob( velocity );
		var (drop, tip, grounded) = motion.GetJumpLand( velocity, is_on_ground, player.GetInt( "movetype" ) == MOVE_WALK );
		vertical *= grounded;
		lateral *= grounded;

		// the muzzle tips around the weapon rather than the eye
		var pivot = weapon.TryGetBoneTransform( ROOT_BONE, out var root ) ? WorldTransform.PointToLocal( root.Position ) : Vector3.Zero;
		position += Vector3.Down * drop - look.Forward * drop * 0.3f;
		var pivot_position = position + rotation * pivot;
		rotation *= new Angles( tip, tip * 0.2f, -tip * 0.4f ).ToRotation();
		position = pivot_position - rotation * pivot;

		position += (look.Forward + Vector3.Up) * vertical * 0.1f + look.Right * lateral * 0.8f;
		rotation = (rotation.Angles() + new Angles( -vertical * 0.4f, -lateral * 0.3f, vertical * 0.5f )).ToRotation();
	}

	// plays the animations for what the weapon just did
	private void Animate( Entity entity )
	{
		var parameters = weapon.Animation.Parameters;

		// the time of the next shot moves on whenever one is fired
		var next_attack = entity.GetFloat( "m_flNextPrimaryAttack" );

		if ( next_attack > last_attack && Input.Down( "Attack1" ) )
			parameters.TryTrigger( "b_attack" );

		last_attack = next_attack;

		if ( Input.Pressed( "Reload" ) && WeaponAmmo.GetClip( entity ) >= 0 && WeaponAmmo.GetReserve( Player.Client.Player, entity ) > 0 )
			parameters.TryTrigger( "b_reload" );

		parameters.TrySet( "b_empty", WeaponAmmo.GetClip( entity ) == 0 );
		parameters.TrySet( "brake", Player.IsHoldingProp ? 1f : 0f );
	}

	// returns a new skinned model that casts no shadow and is drawn over the world
	private SkinnedModelRenderer AddRenderer( string name )
	{
		var target = new GameObject( GameObject, true, name ).AddComponent<SkinnedModelRenderer>();
		target.RenderType = ModelRenderer.ShadowRenderType.Off;
		target.RenderOptions.Game = false;
		target.RenderOptions.Overlay = true;
		return target;
	}
}
