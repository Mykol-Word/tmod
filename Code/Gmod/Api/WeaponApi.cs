using System;
using Vector = System.Numerics.Vector3;

// what is known of a weapon that gmod itself has
public sealed record StockWeapon( string HoldType, string PrintName, int Slot, int SlotPosition, int Clip, int SecondClip, int Weight, string ViewModel, string WorldModel );

// what gmod's weapon and vehicle classes tell
public static class WeaponApi
{
	private const int NO_AMMO = 511;
	private const int NONE = -1;
	private const string MUZZLE_FLASH = "MuzzleFlash";
	private const string PREFIX = "weapon_";
	private const string BASE = "weapon_base";
	private const string HOLD_TYPE = "hold_type";
	private const string TOLD_OWNER = "told_owner";
	public const string SELECTION = "DrawWeaponSelection";

	// how many numbered slots weapons are picked from
	public const int SLOTS = 6;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		void Get( string name, Func<LuaEntity, LuaValue> get )
		{
			api.AddGet( $"Weapon:{name}", get );
		}

		// adds what a script says in its table, and gmod's own weapons in their data
		void GetFact( string name, Func<StockWeapon, LuaValue> stock, LuaValue standard, params string[] path )
		{
			Get( name, weapon =>
			{
				if ( lua.StockWeapons.TryGetValue( weapon.ClassName, out var facts ) )
					return stock( facts );

				LuaValue value = weapon.Table;

				foreach ( var key in path )
				{
					value = value.Table?[key] ?? default;
				}

				return value.IsNil ? standard : value;
			} );
		}

		GetFact( "GetPrintName", facts => facts.PrintName, "", "PrintName" );
		GetFact( "GetSlot", facts => facts.Slot, 0, "Slot" );
		GetFact( "GetSlotPos", facts => facts.SlotPosition, 0, "SlotPos" );
		GetFact( "GetMaxClip1", facts => facts.Clip, NONE, "Primary", "ClipSize" );
		GetFact( "GetMaxClip2", facts => facts.SecondClip, NONE, "Secondary", "ClipSize" );
		GetFact( "GetWeight", facts => facts.Weight, 0, "Weight" );
		GetFact( "GetWeaponViewModel", facts => facts.ViewModel, "", "ViewModel" );
		GetFact( "GetWeaponWorldModel", facts => facts.WorldModel, "", "WorldModel" );
		GetFact( "AllowsAutoSwitchTo", _ => LuaValue.True, LuaValue.True, "AutoSwitchTo" );
		GetFact( "AllowsAutoSwitchFrom", _ => LuaValue.True, LuaValue.True, "AutoSwitchFrom" );

		Get( "GetHoldType", weapon => lua.StockWeapons.TryGetValue( weapon.ClassName, out var facts ) && !weapon.Variables.ContainsKey( HOLD_TYPE ) ? facts.HoldType : GetHoldType( weapon ) );
		api.Add( "Weapon:SetHoldType", call =>
		{
			call.Entity( 1 ).Set( HOLD_TYPE, (LuaValue)call.String( 2 ) );
			lua.Entities.CallScript( call.Entity( 1 ), "SetWeaponHoldType", call.String( 2 ) );
			return call.Return();
		} );

		foreach ( var (index, name) in new[] { "Primary", "Secondary" }.Index() )
		{
			var clip = $"m_iClip{index + 1}";
			var next = $"m_flNext{name}Attack";

			// the server sends one more than is loaded, so that zero can mean no clip
			Get( $"Clip{index + 1}", weapon => EntityApi.GetNumber( weapon, clip ) - 1 );
			api.Add( $"Weapon:SetClip{index + 1}", call =>
			{
				call.Entity( 1 ).Set( clip, call.Number( 2 ) + 1, api.Command );
				return call.Return();
			} );
			Get( $"Get{name}AmmoType", weapon => EntityApi.GetNumber( weapon, $"m_i{name}AmmoType" ) is var type && type == NO_AMMO ? NONE : type );
			Get( $"GetNext{name}Fire", weapon => weapon.Numbers.TryGetValue( next, out var changed ) ? changed : weapon.Source?.GetTime( next ) ?? 0 );
			api.AddSet( $"Weapon:SetNext{name}Fire", next );
		}

		Get( "HasAmmo", weapon => HasAmmo( lua, weapon ) );
		Get( "IsScripted", weapon => !lua.StockWeapons.ContainsKey( weapon.ClassName ) );
		Get( "IsCarriedByLocalPlayer", weapon => EntityApi.GetOwner( lua, weapon ) == lua.LocalPlayer );
		Get( "IsWeaponVisible", weapon => EntityApi.GetHandle( lua, EntityApi.GetOwner( lua, weapon ), "m_hActiveWeapon" ) == weapon );
		api.AddNumber( "Weapon", "Activity", "activity" );
		Get( "LastShootTime", weapon => EntityApi.GetNumber( weapon, "last_shot" ) );
		api.Add( "Weapon:SetLastShootTime", call =>
		{
			call.Entity( 1 ).Set( "last_shot", call.Number( 2, lua.Time ) );
			return call.Return();
		} );
		api.Add( "Weapon:SendWeaponAnim", call =>
		{
			Animate( lua, call.Entity( 1 ), call.Integer( 2 ) );
			return call.Return( LuaValue.True );
		} );
		Get( "GetDeploySpeed", weapon => EntityApi.GetNumber( weapon, "deploy_speed", false, 1 ) );
		api.AddSet( "Weapon:SetDeploySpeed", "deploy_speed" );
		api.Add( "Weapon:CallOnClient", call => call.Return() );
		api.Add( "Weapon:DefaultReload", call => call.Return( Reload( lua, call.Entity( 1 ), call.Integer( 2 ) ) ) );
		api.Add( "Entity:MuzzleFlash", call =>
		{
			var entity = call.Entity( 1 );
			var weapon = EntityApi.GetHandle( lua, entity, "m_hActiveWeapon" );
			lua.World.ShowEffect( new EffectRequest( MUZZLE_FLASH, lua.GetEyes( entity ).Position ) { Entity = weapon.IsValid ? weapon : entity, Attachment = 1 } );
			return call.Return();
		} );

		api.AddGet( "Vehicle:GetDriver", vehicle => EntityApi.GetHandle( lua, vehicle, "m_hPlayer" ) );
		api.Add( "Vehicle:GetPassenger", call => call.Return( call.Integer( 2 ) == 0 ? EntityApi.GetHandle( lua, call.Entity( 1 ), "m_hPlayer" ) : lua.Entities.Null ) );
		api.Add( "Vehicle:GetVehicleViewPosition", call =>
		{
			var driver = EntityApi.GetHandle( lua, call.Entity( 1 ), "m_hPlayer" );

			if ( !driver.IsValid )
				return call.Return( VectorApi.Make( api, Vector.Zero ), AngleApi.Make( api, Vector.Zero ), 0 );

			return call.Return( VectorApi.Make( api, lua.GetEyes( driver ).Position ), AngleApi.Make( api, lua.GetPlace( call.Entity( 1 ) ).Angles ), lua.World.Eyes.FieldOfView );
		} );
		api.AddGet( "Vehicle:IsValidVehicle", _ => LuaValue.True );
		api.Add( "Vehicle:GetAmmo", call => call.Return( NONE, NONE, NONE ) );
	}

	// returns the numbered slot a weapon is picked from, counting from zero, and its place in that
	public static (int Slot, double Position) GetPlace( ClientLua lua, LuaEntity weapon )
	{
		if ( lua.StockWeapons.TryGetValue( weapon.ClassName, out var facts ) )
			return (Math.Clamp( facts.Slot, 0, SLOTS - 1 ), facts.SlotPosition);

		var slot = weapon.Table["Slot"].TryNumber( out var number ) ? (int)Math.Clamp( number, 0, SLOTS - 1 ) : 0;
		return (slot, weapon.Table["SlotPos"].TryNumber( out var position ) ? position : 0);
	}

	// returns true if a weapon's script has its own way to draw it in the menu, or a picture for that
	public static bool DrawsSelection( ClientLua lua, LuaEntity weapon )
	{
		if ( weapon.Table[SELECTION] is not { IsNil: false } own )
			return false;

		var usual = lua.CallLibrary( "weapons", "GetStored", BASE ).Table?[SELECTION] ?? default;
		return own.Reference != usual.Reference || weapon.Table["WepSelectIcon"].TryNumber( out var picture ) && lua.Surface.HasTexture( (int)picture );
	}

	// returns the name to show for a class of weapons, where the table is that of one of them or null
	public static string GetTitle( ClientLua lua, string class_name, LuaTable table = null )
	{
		var script = table ?? lua.CallLibrary( "weapons", "GetStored", class_name ).Table;
		var name = lua.StockWeapons.TryGetValue( class_name, out var facts ) ? facts.PrintName : script?["PrintName"].String?.Text ?? "";
		var title = lua.ReadText( name );

		if ( title.Length > 0 && !title.StartsWith( '#' ) )
			return title;

		return (class_name.StartsWith( PREFIX ) ? class_name[PREFIX.Length..] : class_name).Replace( '_', ' ' );
	}

	// returns the facts from lines of a class and its values
	public static Dictionary<string, StockWeapon> ReadStock( string text )
	{
		return text.Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Select( line => line.TrimEnd().Split( ' ' ) ).ToDictionary( parts => parts[0], parts =>
			new StockWeapon( parts[1], parts[2], int.Parse( parts[3] ), int.Parse( parts[4] ), int.Parse( parts[5] ), int.Parse( parts[6] ), int.Parse( parts[7] ), parts[10], parts[11] ) );
	}

	// returns the names of sounds from lines of a class and what makes each
	public static Dictionary<string, Dictionary<WeaponAct, string>> ReadSounds( string text )
	{
		return text.Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Select( line => line.TrimEnd().Split( ' ' ) ).ToDictionary( parts => parts[0], parts =>
			parts[1..].Select( part => part.Split( '=' ) ).ToDictionary( pair => Enum.Parse<WeaponAct>( pair[0], true ), pair => pair[1] ) );
	}

	// plays the animation a weapon has for an activity
	private static void Animate( ClientLua lua, LuaEntity weapon, int activity )
	{
		weapon.Set( "activity", (double)activity );
		weapon.Restarts++;

		if ( SequenceApi.GetViewModel( lua ) is { IsValid: true } view )
			SequenceApi.PlayActivity( lua, view, activity );
	}

	// starts filling a weapon's clip, which the server finishes, returning false if there is nothing to do
	private static bool Reload( ClientLua lua, LuaEntity weapon, int activity )
	{
		var owner = EntityApi.GetOwner( lua, weapon );
		var size = (weapon.Table["Primary"].Table?["ClipSize"] ?? default).TryNumber( out var number ) ? number : NONE;
		var type = (int)EntityApi.GetNumber( weapon, "m_iPrimaryAmmoType", true, NO_AMMO );
		var ready = EntityApi.GetNumber( weapon, "reload_end" );

		if ( !owner.IsValid || lua.Time < ready || EntityApi.GetNumber( weapon, "m_iClip1" ) - 1 >= size || type == NO_AMMO || PlayerApi.GetAmmo( owner, type ) <= 0 )
			return false;

		Animate( lua, weapon, activity );
		var end = lua.Time + SequenceApi.GetSeconds( lua, weapon );
		weapon.Set( "reload_end", end );
		weapon.Set( "m_flNextPrimaryAttack", end, lua.Api.Command );
		weapon.Set( "m_flNextSecondaryAttack", end, lua.Api.Command );

		if ( owner.Source is { } source )
			lua.World.PlayGesture( source, PlayerGesture.Reload );

		return true;
	}

	// returns how a scripted weapon is held, as its script here or else on the server has it
	public static string GetHoldType( LuaEntity weapon )
	{
		return weapon.Variables.TryGetValue( HOLD_TYPE, out var changed ) ? changed.String.Text : weapon.Source?.Get( "m_strHoldType" ).Text ?? "";
	}

	// tells scripted weapons when someone else has them
	public static void FollowOwners( ClientLua lua )
	{
		// scripts that are told may make weapons come or go
		for ( var i = 0; i < lua.Entities.Weapons.Count; i++ )
		{
			var weapon = lua.Entities.Weapons[i];
			var owner = EntityApi.GetNumber( weapon, "m_hOwner" );

			if ( owner == EntityApi.GetNumber( weapon, TOLD_OWNER ) || lua.StockWeapons.ContainsKey( weapon.ClassName ) )
				continue;

			weapon.Set( TOLD_OWNER, owner );
			lua.Entities.CallScript( weapon, "OwnerChanged" );
		}
	}

	private static bool HasAmmo( ClientLua lua, LuaEntity weapon )
	{
		var owner = EntityApi.GetOwner( lua, weapon );
		var is_used = false;

		for ( var i = 1; i <= 2; i++ )
		{
			var type = (int)EntityApi.GetNumber( weapon, i == 1 ? "m_iPrimaryAmmoType" : "m_iSecondaryAmmoType", true, NO_AMMO );
			var clip = EntityApi.GetNumber( weapon, $"m_iClip{i}" ) - 1;

			if ( clip > 0 || type != NO_AMMO && owner.IsValid && PlayerApi.GetAmmo( owner, type ) > 0 )
				return true;

			is_used |= type != NO_AMMO;
		}

		return !is_used;
	}
}
