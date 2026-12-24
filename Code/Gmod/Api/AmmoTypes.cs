using System;

// a kind of ammo, whose limits and damage may be the names of settings
public sealed record AmmoType( string Name, LuaValue Max, int DamageType, LuaValue PlayerDamage, LuaValue NpcDamage, LuaTable Added = null );

// every kind of ammo, which weapons know by number
public sealed class AmmoTypes
{
	private const int NONE = -1;
	private const int DEFAULT_MAX = 9999;
	private const string LIMIT = "gmod_maxammo";

	private readonly ClientLua lua;
	private readonly List<AmmoType> all = [null];
	private int stock_count;

	public AmmoTypes( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		api.Add( "game.GetAmmoID", call => call.Return( Find( call.String( 1 ) ) ) );
		api.Add( "game.GetAmmoName", call => call.Return( Get( call )?.Name ) );
		api.Add( "game.GetAmmoMax", call => call.Return( Get( call ) is null ? NONE : GetMax( Get( call ) ) ) );
		api.Add( "game.GetAmmoForce", call => call.Return( Get( call )?.Added?["force"] is { IsNumber: true } force ? force : 0 ) );
		api.Add( "game.GetAmmoDamageType", call => call.Return( Get( call )?.DamageType ?? 0 ) );
		api.Add( "game.GetAmmoPlayerDamage", call => call.Return( GetNumber( Get( call )?.PlayerDamage ?? 0 ) ) );
		api.Add( "game.GetAmmoNPCDamage", call => call.Return( GetNumber( Get( call )?.NpcDamage ?? 0 ) ) );
		api.Add( "game.GetAmmoTypes", call =>
		{
			var table = new LuaTable();

			for ( var i = 1; i < all.Count; i++ )
			{
				table[i] = all[i].Name;
			}

			return call.Return( table );
		} );
		api.Add( "game.GetAmmoData", call =>
		{
			if ( Get( call ) is not { } type )
				return call.Return();

			if ( type.Added is not null )
				return call.Return( type.Added );

			return call.Return( new LuaTable { ["name"] = type.Name, ["dmgtype"] = type.DamageType, ["plydmg"] = type.PlayerDamage, ["npcdmg"] = type.NpcDamage, ["maxcarry"] = type.Max, ["tracer"] = 0, ["flags"] = 0, ["force"] = 0, ["minsplash"] = 0, ["maxsplash"] = 0 } );
		} );
	}

	// adds gmod's own types, from lines of a number, name, limit, damage type and damage to players and npcs
	public void AddStock( string text )
	{
		foreach ( var line in text.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.TrimEnd().Split( ' ' );
			all.Add( new AmmoType( parts[1], double.Parse( parts[2] ), int.Parse( parts[3] ), Read( parts[4] ), Read( parts[5] ) ) );
		}

		stock_count = all.Count;
	}

	// adds the types addons made, which gmod asks for once every script has run
	public void AddCustom()
	{
		all.RemoveRange( stock_count, all.Count - stock_count );

		if ( lua.CallLibrary( "game", "BuildAmmoTypes" ).Table is not { } added )
			return;

		foreach ( var value in added.GetList() )
		{
			if ( value.Table is { } type && type["name"].String is { } name )
				all.Add( new AmmoType( name.Text, type["maxcarry"].IsNil ? DEFAULT_MAX : type["maxcarry"], (int)type["dmgtype"].Number, type["plydmg"], type["npcdmg"], type ) );
		}
	}

	// returns the number of a type by its name, or -1 if there is none
	public int Find( string name )
	{
		return all.FindIndex( 1, type => type.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) );
	}

	// returns the number of the type an argument names or already is
	public int FindType( LuaCall call, int index )
	{
		return call[index].IsNumber ? call.Integer( index ) : Find( call.String( index ) );
	}

	private AmmoType Get( LuaCall call )
	{
		return call.Integer( 1 ) is > 0 and var index && index < all.Count ? all[index] : null;
	}

	private double GetMax( AmmoType type )
	{
		return lua.ConVars.Find( LIMIT )?.Number is > 0 and var limit ? limit : GetNumber( type.Max );
	}

	private double GetNumber( LuaValue value )
	{
		return value.String is { } setting && !value.TryNumber( out _ ) ? lua.ConVars.Find( setting.Text )?.Number ?? 0 : value.TryNumber( out var number ) ? number : 0;
	}

	private static LuaValue Read( string text )
	{
		return double.TryParse( text, out var number ) ? number : text;
	}
}
