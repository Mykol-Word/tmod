using System;
using Vector = System.Numerics.Vector3;

// gmod's libraries about the server and what is in its world
public static class GameApi
{
	private const string RAGDOLL = "class C_ClientRagdoll";
	private const string CLIENT_KIND = "CSEnt";

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var client = lua.Client;
		var entities = lua.Entities;

		api.Add( "game.GetMap", call => call.Return( client.Map ) );
		api.Add( "game.MaxPlayers", call => call.Return( client.MaxPlayers ) );
		api.Add( "game.SinglePlayer", call => call.Return( LuaValue.False ) );
		api.Add( "game.IsDedicated", call => call.Return( LuaValue.True ) );
		api.Add( "game.GetWorld", call => call.Return( entities.FindIndex( 0 ) ) );
		api.Add( "game.GetIPAddress", call => call.Return( lua.Address ) );
		api.Add( "game.GetSkillLevel", call => call.Return( client.GetSetting( "skill", 2 ) ) );
		api.Add( "game.GetTimeScale", call => call.Return( client.GetSetting( "host_timescale", 1 ) ) );
		api.Add( "game.AddParticles", call =>
		{
			lua.ParticleSystems.Library.Add( call.String( 1 ) );
			return call.Return();
		} );
		api.Add( "game.Get3DSkyboxInfo", call =>
		{
			if ( client.Player is not { } player || player.GetInt( "m_skybox3d.scale" ) == 0 )
				return call.Return();

			return call.Return( new LuaTable { ["scale"] = player.GetInt( "m_skybox3d.scale" ), ["origin"] = VectorApi.Make( api, player.GetVector( "m_skybox3d.origin" ) ), ["area"] = player.GetInt( "m_skybox3d.area" ) } );
		} );

		api.Add( "engine.ActiveGamemode", call => call.Return( client.Gamemode ) );
		api.Add( "engine.TickInterval", call => call.Return( client.TickInterval ) );
		api.Add( "engine.TickCount", call => call.Return( client.Entities.Tick ) );
		api.Add( "engine.AbsoluteFrameTime", call => call.Return( lua.FrameTime ) );
		api.Add( "engine.ServerFrameTime", call => call.Return( client.ServerFrame.Time, client.ServerFrame.Deviation ) );
		api.Add( "engine.IsPlayingDemo", call => call.Return( LuaValue.False ) );
		api.Add( "engine.IsRecordingDemo", call => call.Return( LuaValue.False ) );
		api.Add( "engine.GetGamemodes", call =>
		{
			var list = new LuaTable();

			foreach ( var name in lua.Gamemodes )
			{
				list.Add( new LuaTable { ["name"] = name, ["title"] = lua.CallLibrary( "gamemode", "Get", name ).Table?["Name"] ?? name, ["maps"] = "", ["menusystem"] = LuaValue.False, ["workshopid"] = "" } );
			}

			return call.Return( list );
		} );

		// nothing of other games can be used here
		api.Add( "engine.GetGames", call => call.Return( new LuaTable() ) );
		api.Add( "engine.GetAddons", call => call.Return( new LuaTable() ) );
		api.Add( "engine.GetUserContent", call => call.Return( new LuaTable() ) );

		api.Add( "ents.GetAll", call => call.Return( PlayerApi.ToList( entities.All ) ) );
		api.Add( "ents.GetCount", call => call.Return( entities.All.Count() ) );
		api.Add( "ents.GetByIndex", call => call.Return( entities.FindIndex( call.Integer( 1 ) ) ) );
		api.Add( "ents.GetMapCreatedEntity", call =>
		{
			var id = call.Integer( 1 );
			return call.Return( entities.All.FirstOrDefault( entity => id > 0 && EntityApi.GetNumber( entity, "m_iMapCreatedID" ) == id ) ?? entities.Null );
		} );
		api.Add( "ents.FindByClass", call => call.Return( FindNamed( entities.All, entity => entity.ClassName, call.String( 1 ) ) ) );
		api.Add( "ents.FindByModel", call => call.Return( FindNamed( entities.All, lua.GetModel, call.String( 1 ) ) ) );
		api.Add( "ents.FindByName", call => call.Return( new LuaTable() ) );
		api.Add( "ents.FindInSphere", call =>
		{
			var (middle, radius) = (call.Vector( 1 ), call.Number( 2 ));
			return call.Return( PlayerApi.ToList( entities.All.Where( entity => GetDistance( lua, entity, middle ) <= radius ) ) );
		} );
		api.Add( "ents.FindInBox", call =>
		{
			var (low, high) = (Vector.Min( call.Vector( 1 ), call.Vector( 2 ) ), Vector.Max( call.Vector( 1 ), call.Vector( 2 ) ));
			return call.Return( PlayerApi.ToList( entities.All.Where( entity => Overlaps( EntityApi.GetWorldBox( lua, entity ), (low, high) ) ) ) );
		} );
		api.Add( "ents.FindInCone", call =>
		{
			var (start, direction, range, narrowness) = (call.Vector( 1 ), SourceMath.Normalize( call.Vector( 2 ) ), call.Number( 3 ), call.Number( 4 ));
			return call.Return( PlayerApi.ToList( entities.All.Where( entity =>
			{
				var offset = lua.GetPlace( entity ).Position - start;
				return offset.Length() <= range && Vector.Dot( SourceMath.Normalize( offset ), direction ) >= narrowness;
			} ) ) );
		} );
		api.Add( "ents.FindAlongRay", call =>
		{
			var (start, end) = (call.Vector( 1 ), call.Vector( 2 ));
			var low = call[3].IsNil ? Vector.Zero : call.Vector( 3 );
			var high = call[4].IsNil ? Vector.Zero : call.Vector( 4 );
			var reach = (Vector.Min( start, end ) + low, Vector.Max( start, end ) + high);
			var found = new LuaTable();

			foreach ( var entity in entities.All )
			{
				if ( entity.Index == 0 )
					continue;

				var (mins, maxs) = EntityApi.GetWorldBox( lua, entity );

				if ( Overlaps( (mins, maxs), reach ) && HitBox( start, end - start, mins - high, maxs - low ) is not null )
					found.Add( entity );
			}

			return call.Return( found );
		} );

		api.Add( "ents.CreateClientside", call => call.Return( entities.Create( call.String( 1 ) ) ) );
		api.Add( "ents.CreateClientProp", call => call.Return( entities.Create( "class C_PhysPropClientside", call.String( 1, "models/error.mdl" ) ) ) );
		api.Add( "Global.ClientsideModel", call => call.Return( entities.Create( "class C_BaseFlex", call.String( 1 ), CLIENT_KIND ) ) );
		api.Add( "Global.ClientsideScene", call => call.Return( entities.Create( "class C_SceneEntity", call.String( 1 ), CLIENT_KIND ) ) );
		api.Add( "Entity:BecomeRagdollOnClient", call =>
		{
			var body = lua.World.LeaveBody( call.Entity( 1 ) );

			if ( body is not null )
				call.Entity( 1 ).IsHidden = true;

			return call.Return( body ?? entities.Null );
		} );
		api.Add( "game.RemoveRagdolls", call =>
		{
			foreach ( var body in entities.All.Where( entity => entity.Source is null && entity.ClassName == RAGDOLL ).ToList() )
			{
				entities.Remove( body );
			}

			return call.Return();
		} );
		api.Add( "Global.ClientsideRagdoll", call => call.Return( entities.Create( RAGDOLL, call.String( 1 ), CLIENT_KIND ) ) );

		api.Add( "physenv.GetGravity", call => call.Return( VectorApi.Make( api, new Vector( 0, 0, -client.GetSetting( "sv_gravity", 600 ) ) ) ) );
		api.Add( "physenv.GetAirDensity", call => call.Return( 2 ) );
		api.Add( "physenv.GetTimeScale", call => call.Return( 1 ) );

		api.Add( "system.IsWindows", call => call.Return( LuaValue.True ) );
		api.Add( "system.IsLinux", call => call.Return( LuaValue.False ) );
		api.Add( "system.IsOSX", call => call.Return( LuaValue.False ) );
		api.Add( "system.IsWindowed", call => call.Return( LuaValue.False ) );
		api.Add( "system.HasFocus", call => call.Return( lua.Screen.HasFocus ) );
		api.Add( "system.BatteryPower", call => call.Return( byte.MaxValue ) );
		api.Add( "system.GetCountry", call => call.Return( lua.Country ) );
		api.Add( "system.AppTime", call => call.Return( lua.RealTime ) );
		api.Add( "system.UpTime", call => call.Return( lua.RealTime ) );
		api.Add( "system.SteamTime", call => call.Return( DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) );
		api.Add( "system.FlashWindow", call => call.Return() );
	}

	// returns how far along a line, from 0 to 1, it first meets an upright box, or null if it does not
	public static float? HitBox( Vector start, Vector delta, Vector low, Vector high )
	{
		var enter = 0f;
		var leave = 1f;

		for ( var i = 0; i < 3; i++ )
		{
			if ( delta[i] == 0 )
			{
				if ( start[i] < low[i] || start[i] > high[i] )
					return null;

				continue;
			}

			var a = (low[i] - start[i]) / delta[i];
			var b = (high[i] - start[i]) / delta[i];
			enter = Math.Max( enter, Math.Min( a, b ) );
			leave = Math.Min( leave, Math.Max( a, b ) );
		}

		return enter <= leave ? enter : null;
	}

	private static bool Overlaps( (Vector Mins, Vector Maxs) a, (Vector Mins, Vector Maxs) b )
	{
		var low = Vector.Max( a.Mins, b.Mins );
		var high = Vector.Min( a.Maxs, b.Maxs );
		return low.X <= high.X && low.Y <= high.Y && low.Z <= high.Z;
	}

	// returns how far a point is from the box around an entity
	private static float GetDistance( ClientLua lua, LuaEntity entity, Vector point )
	{
		var (mins, maxs) = EntityApi.GetWorldBox( lua, entity );
		return Vector.Distance( Vector.Clamp( point, mins, maxs ), point );
	}

	// returns the entities whose name matches, where a star at the end stands for anything
	private static LuaTable FindNamed( IEnumerable<LuaEntity> entities, Func<LuaEntity, string> get_name, string wanted )
	{
		var end = wanted.IndexOf( '*' );
		return PlayerApi.ToList( entities.Where( entity => end < 0 ? get_name( entity ).Equals( wanted, StringComparison.OrdinalIgnoreCase ) : get_name( entity ).StartsWith( wanted[..end], StringComparison.OrdinalIgnoreCase ) ) );
	}
}
