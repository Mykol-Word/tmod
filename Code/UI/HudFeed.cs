using System;

// passes the player's health, ammo and weapons to the hud
public sealed class HudFeed : Component, IHudEvents
{
	private const string NAME_PREFIX = "weapon_";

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
		inventory.Open = is_shown && player.Picked is not null;

		if ( !inventory.Open )
			return;

		inventory.Weapons = player.GetWeapons().Select( weapon => Describe( player, weapon ) ).ToList();
		inventory.Selected = inventory.Weapons.FirstOrDefault( weapon => weapon.Entity == player.Picked );
	}

	// hides what only makes sense while walking around
	void IHudEvents.OnHudVisibility( ref HudElement hidden )
	{
		if ( !IsPlaying )
			hidden |= HudElement.Crosshair | HudElement.ToolInfo;

		if ( SpawnMenuHost.IsOpen )
			hidden |= HudElement.Crosshair | HudElement.ToolInfo | HudElement.Scoreboard;
	}

	// returns the numbers in the corners of the screen
	private VitalsSection.Readout ReadVitals( PlayerControl player )
	{
		var entity = player.Client.Player;
		var weapon = player.Weapon;
		var clip = weapon is null ? -1 : WeaponAmmo.GetClip( weapon );
		var uses_ammo = weapon is not null && WeaponAmmo.UsesAmmo( weapon );
		var clip_size = 0;

		if ( clip >= 0 )
		{
			var name = player.Client.GetClassName( weapon );
			clip_sizes[name] = clip_size = Math.Max( clip, clip_sizes.GetValueOrDefault( name ) );
		}

		return new VitalsSection.Readout
		{
			ShowVitals = true,
			Health = entity.GetInt( "m_iHealth" ),
			MaxHealth = entity.GetInt( "m_iMaxHealth" ),
			Armour = entity.GetInt( "m_ArmorValue" ),
			ShowAmmo = uses_ammo,
			UsesClips = clip >= 0,
			Clip = clip,
			ClipMaxSize = clip_size,
			Reserve = uses_ammo ? WeaponAmmo.GetReserve( entity, weapon ) : 0,
			HasSecondary = uses_ammo && WeaponAmmo.UsesSecondary( weapon ),
			Secondary = uses_ammo ? WeaponAmmo.GetSecondary( entity, weapon ) : 0
		};
	}

	// returns how a weapon looks in the weapon menu
	private static HudWeapon Describe( PlayerControl player, Entity weapon )
	{
		var name = player.Client.GetClassName( weapon );
		var is_empty = WeaponAmmo.UsesAmmo( weapon ) && WeaponAmmo.GetClip( weapon ) <= 0 && WeaponAmmo.GetReserve( player.Client.Player, weapon ) == 0;
		var title = name.StartsWith( NAME_PREFIX ) ? name[NAME_PREFIX.Length..] : name;
		return new HudWeapon( weapon, title.Replace( '_', ' ' ), player.GetSlot( weapon ), StandIn.ForWeapon( name )?.IconPath, is_empty );
	}
}
