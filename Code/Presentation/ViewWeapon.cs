using System;

// shows the player's own weapon in front of the camera
public sealed class ViewWeapon : Component
{
	private const float KICK_DISTANCE = 3f;
	private const float KICK_ANGLE = 6f;
	private const float KICK_RECOVERY = 10f;
	private const float BOB_DISTANCE = 0.4f;
	private const float BOB_SPEED = 9f;
	private const float FULL_BOB_SPEED = 400f;

	private static readonly Vector3 HELD_AT = new( 18f, -7f, -7f );

	private ModelRenderer weapon;
	private string shown = "";
	private float last_attack;
	private float kick;
	private float steps;

	public PlayerControl Player { get; set; }

	protected override void OnStart()
	{
		weapon = AddComponent<ModelRenderer>();
		weapon.RenderType = ModelRenderer.ShadowRenderType.Off;
	}

	// moves the weapon to where the camera is now
	public void Refresh( float speed )
	{
		var entity = Player.IsAlive ? Player.Weapon : null;
		var name = entity is null ? "" : Player.Client.GetClassName( entity );

		if ( name != shown )
		{
			shown = name;
			weapon.Model = StandIn.ForWeapon( name )?.WorldModel;
			last_attack = entity?.GetFloat( "m_flNextPrimaryAttack" ) ?? 0;
		}

		weapon.Enabled = weapon.Model is not null;

		if ( !weapon.Enabled )
			return;

		UpdateKick( entity );

		var amount = (speed / FULL_BOB_SPEED).Clamp( 0, 1 );
		steps += Time.Delta * BOB_SPEED * amount;
		var bob = new Vector3( 0, MathF.Sin( steps ), MathF.Abs( MathF.Cos( steps ) ) ) * BOB_DISTANCE * amount;

		var camera = Scene.Camera.WorldTransform;
		WorldPosition = camera.PointToWorld( HELD_AT + bob + Vector3.Backward * kick * KICK_DISTANCE );
		WorldRotation = camera.Rotation * Rotation.FromPitch( -kick * KICK_ANGLE );
	}

	// returns where the barrel ends, or the camera if there is no barrel to see
	public Vector3 GetMuzzle()
	{
		var muzzle = weapon.Model?.Attachments.All.FirstOrDefault( attachment => attachment.Name == "muzzle" );
		return muzzle is null ? Scene.Camera.WorldPosition : WorldTransform.PointToWorld( muzzle.WorldTransform.Position );
	}

	// pushes the weapon back when it fires, which the server shows by moving on the time of its next shot
	private void UpdateKick( Entity entity )
	{
		var next_attack = entity.GetFloat( "m_flNextPrimaryAttack" );

		if ( next_attack > last_attack && Input.Down( "Attack1" ) )
			kick = 1;

		last_attack = next_attack;
		kick = kick.LerpTo( 0, (Time.Delta * KICK_RECOVERY).Clamp( 0, 1 ) );
	}
}
