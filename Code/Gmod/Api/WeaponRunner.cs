using System;

// calls what a scripted weapon does with the player's commands, before the server has seen them
public sealed class WeaponRunner
{
	private const int FROZEN = 64;

	private readonly ClientLua lua;
	private LuaEntity held;

	// the weapon the player holds if a script makes it work, or null
	public LuaEntity Scripted => held is { IsValid: true } && !lua.StockWeapons.ContainsKey( held.ClassName ) ? held : null;

	// true while the weapon draws the point it aims at by itself
	public bool HidesCrosshair { get; private set; }

	// the weapon that is chosen in the game's menu and where that shows it, for its script to draw, or null
	public (LuaEntity Weapon, float X, float Y, float Width, float Height, float Alpha)? Selection { get; set; }

	public WeaponRunner( ClientLua lua )
	{
		this.lua = lua;
	}

	// has the weapon that is chosen in the menu draw its picture and what it says about itself
	public void DrawSelection()
	{
		if ( Selection is { Weapon.IsValid: true } place )
			lua.Entities.CallScript( place.Weapon, WeaponApi.SELECTION, Math.Round( place.X ), Math.Round( place.Y ), Math.Round( place.Width ), Math.Round( place.Height ), Math.Round( place.Alpha * 255 ) );
	}

	// lets the weapon act on a command
	public void Run( UserCommand command )
	{
		var player = lua.LocalPlayer;

		if ( !player.IsValid )
			return;

		var outer = lua.Time;
		lua.Time = lua.GetTime( command );
		lua.Api.Command = command.Number;

		if ( CanAct( player ) )
			Act( player );
		else
			Switch( null );

		lua.Api.Command = 0;
		lua.Time = outer;
	}

	// returns what a function of the weapon in hand gives, or nil if it is not scripted or has none
	public LuaValue Call( string name, params ReadOnlySpan<LuaValue> arguments )
	{
		return Scripted is { } weapon ? lua.Entities.CallScript( weapon, name, arguments ) : default;
	}

	// draws the point the weapon aims at the way it wants, if it does that by itself
	public void DrawCrosshair()
	{
		HidesCrosshair = false;

		if ( Scripted is not { } weapon || lua.RunHook( "HUDShouldDraw", "CHudCrosshair" ) is { IsNil: false, IsTrue: false } )
			return;

		var is_drawn = weapon.Table["DrawCrosshair"];
		HidesCrosshair = !is_drawn.IsNil && !is_drawn.IsTrue || Call( "DoDrawCrosshair", lua.Screen.Width / 2, lua.Screen.Height / 2 ).IsTrue;
	}

	private void Act( LuaEntity player )
	{
		var weapon = EntityApi.GetHandle( lua, player, "m_hActiveWeapon" );
		Switch( weapon.IsValid ? weapon : null );

		if ( Scripted is null )
			return;

		Call( "Think" );

		if ( IsDue( player, "m_flNextAttack" ) && !TryAttack( PlayerButtons.Attack2, "Secondary" ) )
			TryAttack( PlayerButtons.Attack, "Primary" );

		if ( (lua.Buttons & PlayerButtons.Reload) != 0 && IsDue( player, "m_flNextAttack" ) )
			Call( "Reload" );
	}

	private bool CanAct( LuaEntity player )
	{
		if ( EntityApi.GetNumber( player, "m_lifeState" ) != 0 || ((int)EntityApi.GetNumber( player, "m_fFlags" ) & FROZEN) != 0 )
			return false;

		return !EntityApi.GetHandle( lua, player, "m_hVehicle" ).IsValid || EntityApi.GetNumber( player, "m_bUseWeaponsInVehicle" ) != 0;
	}

	// tells the last weapon that it is put away and the next that it is taken out
	private void Switch( LuaEntity weapon )
	{
		if ( weapon == held )
			return;

		if ( Scripted is not null )
			Call( "Holster", weapon ?? lua.Entities.Null );

		held = weapon;
		Call( "Deploy" );
	}

	// attacks if its button is held and it is time, returning true if so
	private bool TryAttack( PlayerButtons button, string kind )
	{
		if ( (lua.Buttons & button) == 0 || !IsDue( Scripted, $"m_flNext{kind}Attack" ) )
			return false;

		if ( Scripted.Table[kind].Table?["Automatic"].IsTrue != true && (lua.LastButtons & button) != 0 )
			return false;

		Call( $"{kind}Attack" );
		return true;
	}

	private bool IsDue( LuaEntity entity, string property )
	{
		return entity is not null && (entity.Numbers.TryGetValue( property, out var changed ) ? changed : entity.Source.GetTime( property )) <= lua.Time;
	}
}
