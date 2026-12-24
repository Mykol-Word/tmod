// draws the crosshair of the weapon in hand
public sealed class Crosshair : Component
{
	private static readonly Color CAN_SHOOT = Color.White;
	private static readonly Color CANNOT_SHOOT = Color.Red;

	protected override void OnPreRender()
	{
		if ( ServerSession.Player is not { IsAlive: true, IsSeated: false } player || !Hud.IsVisible( HudElement.Crosshair ) )
			return;

		var weapon = player.Weapon;
		var is_empty = weapon is not null && WeaponAmmo.UsesAmmo( weapon ) && WeaponAmmo.GetClip( weapon ) <= 0 && WeaponAmmo.GetReserve( player.Client.Player, weapon ) == 0;
		var draw = weapon is null ? null : StandIn.ForWeapon( player.Client.GetClassName( weapon ) )?.Crosshair;
		using var painter = Scene.Camera.BeginHud();
		(draw ?? Crosshairs.Pistol)( painter, Screen.Size / 2, is_empty ? CANNOT_SHOOT : CAN_SHOOT );
	}
}
