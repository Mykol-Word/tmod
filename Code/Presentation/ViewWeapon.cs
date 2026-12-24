using System;
using Sandbox.Animation;

// shows the player's own weapon and arms in front of the camera
public sealed class ViewWeapon : Component
{
	private const string ARMS = "weapons/shared/first_person/v_first_person_arms_human.vmdl";
	private const string MUZZLE = "muzzle";
	private const float BOB_DISTANCE = 0.3f;
	private const float BOB_SPEED = 9f;
	private const float FULL_BOB_SPEED = 400f;
	private const float SWAY_AMOUNT = 0.05f;
	private const float SWAY_LIMIT = 4f;
	private const float SWAY_RECOVERY = 10f;

	private SkinnedModelRenderer weapon;
	private SkinnedModelRenderer arms;
	private string shown = "";
	private float last_attack;
	private float steps;
	private Rotation last_look;
	private Vector2 sway;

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
	public void Refresh( float speed )
	{
		var entity = Player.IsAlive && !Player.IsSeated ? Player.Weapon : null;
		var name = entity is null ? "" : Player.Client.GetClassName( entity );

		if ( name != shown )
			Show( name, entity );

		weapon.Enabled = weapon.Model is not null;
		arms.Enabled = weapon.Enabled;

		if ( !weapon.Enabled )
			return;

		Place( speed );
		Animate( entity );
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
		weapon.Animation.Graph = stand_in is null ? null : Graph.Load( stand_in.GraphPath );
		last_attack = entity?.GetFloat( "m_flNextPrimaryAttack" ) ?? 0;
	}

	// puts the weapon in front of the camera, trailing behind turns and rocking with steps
	private void Place( float speed )
	{
		var camera = Scene.Camera.WorldTransform;
		var turn = (last_look.Inverse * camera.Rotation).Angles();
		last_look = camera.Rotation;
		sway += new Vector2( turn.pitch, turn.yaw ) * SWAY_AMOUNT;
		sway = sway.LerpTo( Vector2.Zero, (Time.Delta * SWAY_RECOVERY).Clamp( 0, 1 ) ).Clamp( -SWAY_LIMIT, SWAY_LIMIT );

		var amount = (speed / FULL_BOB_SPEED).Clamp( 0, 1 );
		steps += Time.Delta * BOB_SPEED * amount;
		var bob = new Vector3( 0, MathF.Sin( steps ), MathF.Abs( MathF.Cos( steps ) ) ) * BOB_DISTANCE * amount;

		WorldPosition = camera.PointToWorld( bob );
		WorldRotation = camera.Rotation * Rotation.From( -sway.x, -sway.y, 0 );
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

	// returns a new skinned model that casts no shadow
	private SkinnedModelRenderer AddRenderer( string name )
	{
		var target = new GameObject( GameObject, true, name ).AddComponent<SkinnedModelRenderer>();
		target.RenderType = ModelRenderer.ShadowRenderType.Off;
		return target;
	}
}
