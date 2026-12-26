// passes the player's health, ammo and weapons to the hud
public sealed class HudFeed : Component, IHudEvents
{
	private HudNumbers vitals;
	private InventorySection inventory;

	private static bool IsPlaying => ServerSession.Player is { Client.Player: not null, IsAlive: true };

	protected override void OnUpdate()
	{
		vitals = HudLayer.FindSection( this, vitals );
		inventory = HudLayer.FindSection( this, inventory );

		if ( vitals is null || inventory is null )
			return;

		var player = ServerSession.Player;
		var is_shown = IsPlaying && !SpawnMenuHost.IsOpen;

		vitals.Data = is_shown ? ReadVitals( player ) : default;
		inventory.Open = is_shown && player.Picked is not null && Hud.IsVisible( HudElement.Inventory );

		ServerSession.Lua?.Lua?.Weapon.Selection = null;

		if ( !inventory.Open )
			return;

		inventory.Weapons = player.GetWeapons().Select( weapon => Describe( player, weapon ) ).ToList();
		inventory.Selected = inventory.Weapons.FirstOrDefault( weapon => weapon.Entity == player.Picked );

		// what has a picture here does not need its script to draw one
		if ( inventory.Selected is { Icon: null } selected && inventory.SelectedTile is { Alpha: > 0 } tile )
			player.Lua.Lua.Weapon.Selection = (player.Lua.Lua.Entities.Find( selected.Entity ), tile.Area.Left, tile.Area.Top, tile.Area.Width, tile.Area.Height, tile.Alpha);
	}

	// hides what only makes sense while walking around
	void IHudEvents.OnHudVisibility( ref HudElement hidden )
	{
		if ( !IsPlaying )
			hidden |= HudElement.Crosshair;

		if ( SpawnMenuHost.IsOpen )
			hidden |= HudElement.Crosshair | HudElement.Scoreboard;
	}

	// returns the numbers in the corners of the screen
	private HudReadout ReadVitals( PlayerControl player )
	{
		var entity = player.Client.Player;
		var weapon = player.Weapon;
		var clip = weapon is null ? -1 : WeaponAmmo.GetClip( weapon );
		var uses_ammo = weapon is not null && WeaponAmmo.UsesAmmo( weapon );
		var reserve = uses_ammo ? WeaponAmmo.GetReserve( entity, weapon ) : 0;
		var second = uses_ammo && WeaponAmmo.UsesSecondary( weapon ) ? WeaponAmmo.GetSecondary( entity, weapon ) : -1;

		if ( weapon is not null && AmmoDisplay.Read( player.Lua.Lua ) is { } display )
			(uses_ammo, clip, reserve, second) = (display.IsShown, display.Clip, display.Reserve, display.Secondary);

		return new HudReadout( Hud.IsVisible( HudElement.Vitals ), entity.GetInt( "m_iHealth" ), player.Client.Armour, uses_ammo && Hud.IsVisible( HudElement.Ammo ), clip, reserve, second );
	}

	// returns how a weapon looks in the weapon menu
	private static HudWeapon Describe( PlayerControl player, Entity weapon )
	{
		var name = player.Client.GetClassName( weapon );
		var is_empty = WeaponAmmo.UsesAmmo( weapon ) && WeaponAmmo.GetClip( weapon ) <= 0 && WeaponAmmo.GetReserve( player.Client.Player, weapon ) == 0;
		var icon = WeaponApi.DrawsSelection( player.Lua.Lua, player.Lua.Lua.Entities.Find( weapon ) ) ? null : StandIn.ForWeapon( name )?.IconPath;
		return new HudWeapon( weapon, player.GetTitle( weapon ), player.GetSlot( weapon ), icon, is_empty );
	}
}
