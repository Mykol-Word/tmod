using System;

// passes the player's health, ammo and weapons to the hud
public sealed class HudFeed : Component, IHudEvents
{
	[Property, Group( "Warning" )] public Color WarningColor { get; set; } = new( 0.9f, 0.26f, 0f );
	[Property, Group( "Warning" ), Range( 0, 1 )] public float WarningPulseAmount { get; set; } = 0.24f;
	[Property, Group( "Warning" ), Range( 0, 6 )] public float WarningPulseRate { get; set; } = 0.5f;
	[Property, Group( "Warning" ), Range( 0, 1 )] public float LowHealthFraction { get; set; } = 0.2f;
	[Property, Group( "Warning" ), Range( 0, 1 )] public float LowAmmoFraction { get; set; } = 0.3f;
	[Property, Group( "Damage Flash" )] public Color DamageFlashColor { get; set; } = new( 1.5f, 0.4f, 0.03f );
	[Property, Group( "Damage Flash" ), Range( 0, 1 )] public float DamageFlashDuration { get; set; } = 0.15f;

	// the most each weapon class has been seen with, since servers do not send how much a clip holds
	private readonly Dictionary<string, int> clip_sizes = new();

	private VitalsSection vitals;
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

		vitals.Settings = this;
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
	private VitalsSection.Readout ReadVitals( PlayerControl player )
	{
		var entity = player.Client.Player;
		var weapon = player.Weapon;
		var clip = weapon is null ? -1 : WeaponAmmo.GetClip( weapon );
		var uses_ammo = weapon is not null && WeaponAmmo.UsesAmmo( weapon );
		var reserve = uses_ammo ? WeaponAmmo.GetReserve( entity, weapon ) : 0;
		var second = uses_ammo && WeaponAmmo.UsesSecondary( weapon ) ? WeaponAmmo.GetSecondary( entity, weapon ) : -1;
		var clip_size = 0;

		if ( weapon is not null && AmmoDisplay.Read( player.Lua.Lua ) is { } display )
			(uses_ammo, clip, reserve, second) = (display.IsShown, display.Clip, display.Reserve, display.Secondary);

		if ( clip >= 0 )
		{
			var name = player.Client.GetClassName( weapon );
			clip_sizes[name] = clip_size = Math.Max( clip, clip_sizes.GetValueOrDefault( name ) );
		}

		return new VitalsSection.Readout
		{
			ShowVitals = Hud.IsVisible( HudElement.Vitals ),
			Health = entity.GetInt( "m_iHealth" ),
			MaxHealth = entity.GetInt( "m_iMaxHealth" ),
			Armour = player.Client.Armour,
			ShowAmmo = uses_ammo && Hud.IsVisible( HudElement.Ammo ),
			UsesClips = clip >= 0,
			Clip = clip,
			ClipMaxSize = clip_size,
			Reserve = Math.Max( reserve, 0 ),
			HasSecondary = second >= 0,
			Secondary = Math.Max( second, 0 )
		};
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
