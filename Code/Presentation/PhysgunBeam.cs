// aims sandbox mode's physgun beam at what the server says the player holds
public sealed class PhysgunBeam : Component
{
	private const float REACH = 4096f;

	private Physgun physgun;
	private Entity last_held;

	public ViewWeapon View { get; set; }
	public PlayerControl Player { get; set; }

	protected override void OnAwake()
	{
		physgun = AddComponent<Physgun>();
	}

	// redraws the beam from where the weapon is now
	public void Refresh()
	{
		var held = Player.HeldProp;
		Tell( held?.Entity );

		if ( Player.Weapon is not { } weapon || Player.Client.GetClassName( weapon ) != PlayerControl.PHYSGUN || !PlayerActionApi.AllowsBeam( Player.Lua.Lua, Player.Client.Player, weapon, Player.IsBeamOn, held?.Entity ) || !Player.IsBeamOn )
		{
			physgun.CloseBeam();
			return;
		}

		var camera = Scene.Camera.WorldTransform;
		var trace = Scene.Trace.Ray( camera.Position, camera.Position + camera.Forward * REACH ).Run();
		var end = held?.WorldTransform.PointToWorld( Player.Weapon.GetVector( "m_vHitPosLocal" ) ) ?? trace.EndPosition;
		var normal = held is null && trace.Hit ? trace.Normal : -camera.Forward;
		physgun.UpdateBeam( new Transform( View.GetMuzzle().Position, camera.Rotation ), camera.Forward, end, normal, held is not null, Player.BeamColour );

		if ( held is not null && Input.Pressed( "Attack2" ) )
			FreezeEffect.Play( held.GameObject, true, Player.BeamColour, new[] { held.GameObject } );
	}

	// tells scripts what the player took hold of or let go
	private void Tell( Entity target )
	{
		if ( target == last_held )
			return;

		var lua = Player.Lua.Lua;

		if ( last_held is not null )
			lua.RunHook( "PhysgunDrop", lua.LocalPlayer, lua.Entities.Find( last_held ) );

		if ( target is not null )
			lua.RunHook( "PhysgunPickup", lua.LocalPlayer, lua.Entities.Find( target ) );

		last_held = target;
	}
}
