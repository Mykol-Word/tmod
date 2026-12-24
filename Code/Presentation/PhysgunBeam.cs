// aims sandbox mode's physgun beam at what the server says the player holds
public sealed class PhysgunBeam : Component
{
	private const float REACH = 4096f;

	private Physgun physgun;

	public ViewWeapon View { get; set; }
	public PlayerControl Player { get; set; }

	protected override void OnAwake()
	{
		physgun = AddComponent<Physgun>();
	}

	// redraws the beam from where the weapon is now
	public void Refresh()
	{
		if ( !Player.IsBeamOn )
		{
			physgun.CloseBeam();
			return;
		}

		var camera = Scene.Camera.WorldTransform;
		var trace = Scene.Trace.Ray( camera.Position, camera.Position + camera.Forward * REACH ).Run();
		var held = Player.HeldProp;
		var end = held?.WorldTransform.PointToWorld( Player.Weapon.GetVector( "m_vHitPosLocal" ) ) ?? trace.EndPosition;
		var normal = held is null && trace.Hit ? trace.Normal : -camera.Forward;
		physgun.UpdateBeam( new Transform( View.GetMuzzle().Position, camera.Rotation ), camera.Forward, end, normal, held?.GameObject );

		if ( held is not null && Input.Pressed( "Attack2" ) )
			FreezeEffect.Play( held.GameObject, true, Physgun.DefaultBeamColor, new[] { held.GameObject } );
	}
}
