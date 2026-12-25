using System;
using Vector = System.Numerics.Vector3;

// what gmod's player class tells about a player
public static class PlayerApi
{
	private const int PLAYER_JUMP = 2;
	private const int PLAYER_ATTACK = 5;
	private const int PLAYER_RELOAD = 7;
	private const string RESOURCE_PROPERTY = "m_iPing.000";
	private const int MAX_INFO = 259;
	private const int DUCKING = 2;
	private const int MAX_WEAPONS = 48;
	private const int AMMO_TYPES = 256;

	private static readonly Vector HULL_LOW = new( -16, -16, 0 );
	private static readonly Vector HULL_HIGH = new( 16, 16, 72 );
	private static readonly Vector DUCKED_HIGH = new( 16, 16, 36 );

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var entities = lua.Entities;

		void Get( string name, Func<LuaEntity, LuaValue> get )
		{
			api.AddGet( $"Player:{name}", get );
		}

		void GetEntity( string name, string property )
		{
			Get( name, player => EntityApi.GetHandle( lua, player, property ) );
		}

		api.Add( "Global.LocalPlayer", call => call.Return( lua.LocalPlayer ) );
		api.Add( "Global.Player", call => call.Return( FindUser( lua, call.Integer( 1 ) ) ) );
		api.Add( "player.GetAll", call => call.Return( ToList( GetAll( lua ) ) ) );
		api.Add( "player.GetHumans", call => call.Return( ToList( GetAll( lua ).Where( player => !IsBot( lua, player ) ) ) ) );
		api.Add( "player.GetBots", call => call.Return( ToList( GetAll( lua ).Where( player => IsBot( lua, player ) ) ) ) );
		api.Add( "player.GetCount", call => call.Return( GetAll( lua ).Count() ) );
		api.Add( "player.GetByID", call => call.Return( entities.FindIndex( call.Integer( 1 ) ) ) );

		foreach ( var name in new[] { "Nick", "Name", "GetName" } )
		{
			Get( name, player => FindInfo( lua, player )?.Name is { } nick ? LuaText.ToBytes( nick ) : "" );
		}

		Get( "UserID", player => FindInfo( lua, player )?.UserId ?? -1 );
		Get( "SteamID", player => FindInfo( lua, player )?.NetworkId ?? "" );
		Get( "SteamID64", player => (FindInfo( lua, player )?.SteamId ?? 0).ToString() );
		Get( "AccountID", player => (uint)(FindInfo( lua, player )?.SteamId ?? 0) );
		Get( "UniqueID", player => Crc32.Compute( System.Text.Encoding.Latin1.GetBytes( $"gm_{FindInfo( lua, player )?.NetworkId}_gm" ) ).ToString() );
		Get( "IsBot", player => IsBot( lua, player ) );
		Get( "GetFriendStatus", player => IsBot( lua, player ) ? "error_nofriendid" : "none" );
		Get( "GetPlayerInfo", player => new LuaTable
		{
			["name"] = FindInfo( lua, player )?.Name,
			["userid"] = FindInfo( lua, player )?.UserId ?? 0,
			["guid"] = FindInfo( lua, player )?.NetworkId,
			["fakeplayer"] = IsBot( lua, player )
		} );
		Get( "IsListenServerHost", _ => LuaValue.False );

		Get( "Ping", player => GetScore( lua, player, "m_iPing" ) );
		Get( "Frags", player => GetScore( lua, player, "m_iScore" ) );
		Get( "Deaths", player => GetScore( lua, player, "m_iDeaths" ) );
		Get( "PacketLoss", _ => 0 );
		Get( "Team", player => EntityApi.GetNumber( player, "m_iTeamNum" ) );
		Get( "Alive", player => EntityApi.GetNumber( player, "m_lifeState" ) == 0 );
		Get( "Armor", player => player.Source?.GetInt( "m_ArmorValue" ) is > 0 and var armour ? armour : GetScore( lua, player, "m_iArmor" ) );
		api.AddNumber( "Player", "MaxArmor", "m_iMaxArmor" );
		api.AddNumber( "Player", "SuitPower", "m_flSuitPower", false );
		api.AddNumber( "Player", "MaxSpeed", "m_flMaxspeed", false );
		api.AddNumber( "Player", "WalkSpeed", "m_fWalkSpeed", false, 200 );
		api.AddNumber( "Player", "RunSpeed", "m_fSprintSpeed", false, 400 );
		api.AddNumber( "Player", "SlowWalkSpeed", "m_fSlowWalkSpeed", false, 100 );
		api.AddNumber( "Player", "CrouchedWalkSpeed", "m_fCrouchedWalkSpeed", false, 0.3 );
		api.AddNumber( "Player", "LadderClimbSpeed", "m_fLadderSpeed", false, 200 );
		api.AddNumber( "Player", "DuckSpeed", "m_fDuckSpeed", false, 0.1 );
		api.AddNumber( "Player", "UnDuckSpeed", "m_fUnDuckSpeed", false, 0.1 );
		api.AddNumber( "Player", "JumpPower", "m_JumpPower", false, 200 );
		api.AddNumber( "Player", "StepSize", "m_StepSize", false, 18 );
		api.AddNumber( "Player", "LaggedMovementValue", "m_flLaggedMovementValue", false, 1 );
		api.AddNumber( "Player", "ClassID", "m_PlayerClass" );
		api.AddNumber( "Player", "ObserverMode", "m_iObserverMode" );
		api.AddNumber( "Player", "DrivingMode", "m_DrivingMode" );
		api.AddNumber( "Player", "VoiceVolumeScale", "voice_volume", false, 1 );

		foreach ( var (name, property) in new[] { ("CanZoom", "m_bCanZoom"), ("CanWalk", "m_bCanWalk"), ("AllowWeaponsInVehicle", "m_bUseWeaponsInVehicle"), ("AllowFullRotation", "allow_full_rotation"), ("AvoidPlayers", "avoid_players"), ("NoCollideWithTeammates", "no_collide_with_teammates") } )
		{
			Get( $"Get{name}", player => EntityApi.GetNumber( player, property ) != 0 );
			api.AddSet( $"Player:Set{name}", property );
		}

		api.AddVector( "Player", "PlayerColor", "m_PlayerColor" );
		api.AddVector( "Player", "WeaponColor", "m_WeaponColor" );
		api.AddVector( "Player", "ViewOffset", "m_ViewOffset" );
		api.AddVector( "Player", "ViewOffsetDucked", "m_ViewOffsetDucked" );
		Get( "GetCurrentViewOffset", player => VectorApi.Make( api, lua.GetEyes( player ).Position - lua.GetPlace( player ).Position ) );

		GetEntity( "GetActiveWeapon", "m_hActiveWeapon" );
		GetEntity( "GetPreviousWeapon", "m_hLastWeapon" );
		GetEntity( "GetVehicle", "m_hVehicle" );
		GetEntity( "GetRagdollEntity", "m_hRagdoll" );
		GetEntity( "GetObserverTarget", "m_hObserverTarget" );
		GetEntity( "GetEntityInUse", "m_hUseEntity" );
		GetEntity( "GetHands", "m_Hands" );
		GetEntity( "GetHoveredWidget", "m_HoveredWidget" );
		GetEntity( "GetPressedWidget", "m_PressedWidget" );
		GetEntity( "GetDrivingEntity", "m_Driving" );
		Get( "IsDrivingEntity", player => EntityApi.GetHandle( lua, player, "m_Driving" ).IsValid );
		Get( "InVehicle", player => EntityApi.GetHandle( lua, player, "m_hVehicle" ).IsValid );
		Get( "GetViewEntity", player => EntityApi.GetHandle( lua, player, "m_hViewEntity" ) is { IsValid: true } view ? view : player );
		api.Add( "Player:GetViewModel", call => call.Return( SequenceApi.GetViewModel( lua, call.Entity( 1 ), call.Integer( 2, 0 ) ) ) );

		Get( "GetWeapons", player => ToList( GetWeapons( lua, player ) ) );
		api.Add( "Player:GetWeapon", call => call.Return( FindWeapon( lua, call ) ?? entities.Null ) );
		api.Add( "Player:HasWeapon", call => call.Return( FindWeapon( lua, call ) is not null ) );
		api.Add( "Player:GetAmmoCount", call => call.Return( GetAmmo( call.Entity( 1 ), lua.Ammo.FindType( call, 2 ) ) ) );
		api.Add( "Player:GetAmmo", call =>
		{
			var table = new LuaTable();

			for ( var i = 1; i < AMMO_TYPES; i++ )
			{
				if ( GetAmmo( call.Entity( 1 ), i ) is > 0 and var count )
					table[i] = count;
			}

			return call.Return( table );
		} );
		api.Add( "Player:SetAmmo", call =>
		{
			call.Entity( 1 ).Set( $"m_iAmmo.{lua.Ammo.FindType( call, 3 ):000}", call.Number( 2 ), api.Command );
			return call.Return();
		} );
		api.Add( "Player:RemoveAmmo", call =>
		{
			var type = lua.Ammo.FindType( call, 3 );
			call.Entity( 1 ).Set( $"m_iAmmo.{type:000}", Math.Max( GetAmmo( call.Entity( 1 ), type ) - call.Number( 2 ), 0 ), api.Command );
			return call.Return();
		} );

		Get( "GetShootPos", player => VectorApi.Make( api, lua.GetEyes( player ).Position ) );
		Get( "GetAimVector", player => VectorApi.Make( api, player == lua.LocalPlayer && lua.Client.Commands.Input.Pointing is { } way ? way : SourceMath.GetAxes( lua.GetEyes( player ).Angles ).Forward ) );
		Get( "LocalEyeAngles", player => AngleApi.Make( api, lua.GetEyes( player ).Angles ) );
		Get( "GetRenderAngles", player => AngleApi.Make( api, lua.GetPlace( player ).Angles ) );
		Get( "GetFOV", player => player == lua.LocalPlayer ? lua.World.Eyes.FieldOfView : EntityApi.GetNumber( player, "m_iFOV", false ) );
		api.Add( "Player:SetFOV", call =>
		{
			SetFieldOfView( lua, call.Entity( 1 ), call.Number( 2, 0 ), call.Number( 3, 0 ) );
			return call.Return();
		} );

		// the server moves the view and rewinds others by itself, and tells the player about the first
		foreach ( var name in new[] { "ViewPunch", "ViewPunchReset", "SetViewPunchAngles", "SetViewPunchVelocity", "LagCompensation" } )
		{
			api.Add( $"Player:{name}", call => call.Return() );
		}

		AddGestures( lua );
		Get( "GetViewPunchAngles", player => AngleApi.Make( api, player.Source?.GetVector( "m_vecPunchAngle" ) ?? default ) );
		Get( "GetPunchAngle", player => AngleApi.Make( api, player.Source?.GetVector( "m_vecPunchAngle" ) ?? default ) );
		Get( "GetViewPunchVelocity", player => AngleApi.Make( api, player.Source?.GetVector( "m_vecPunchAngleVel" ) ?? default ) );
		api.Add( "Player:SetEyeAngles", call =>
		{
			var angles = call.Angle( 2 );

			if ( call.Entity( 1 ) == lua.LocalPlayer )
				lua.Client.Turn( angles.X, angles.Y );

			return call.Return();
		} );

		AddKeys( lua );
		AddHulls( api );

		Get( "Crouching", player => ((int)EntityApi.GetNumber( player, "m_fFlags" ) & DUCKING) != 0 );
		Get( "IsSprinting", player => IsHeld( lua, player, PlayerButtons.Speed ) );
		Get( "IsWalking", player => EntityApi.GetNumber( player, "m_fIsWalking" ) != 0 );
		Get( "IsSuitEquipped", player => EntityApi.GetNumber( player, "m_bWearingSuit" ) != 0 );
		Get( "IsTyping", player => EntityApi.GetNumber( player, "m_bIsTyping" ) != 0 );
		Get( "IsWorldClickingDisabled", player => EntityApi.GetNumber( player, "m_bDisableWorldClicking" ) != 0 );
		Get( "FlashlightIsOn", player => ((int)EntityApi.GetNumber( player, "m_fEffects" ) & 4) != 0 );
		Get( "ShouldDrawLocalPlayer", player => player == lua.LocalPlayer && lua.World.IsPlayerShown );
		api.Add( "Player:DrawViewModel", call =>
		{
			lua.World.HidesViewModel = !call[2].IsTrue;
			return call.Return();
		} );

		api.Add( "Player:GetInfo", call => call.Return( Cut( lua.ConVars.Find( call.String( 2 ) )?.Text ?? "" ) ) );
		api.Add( "Player:GetInfoNum", call => call.Return( LuaNumber.TryParse( lua.ConVars.Find( call.String( 2 ) )?.Text ?? "", out var number ) ? number : call.Number( 3 ) ) );
		api.Add( "Player:ConCommand", call =>
		{
			lua.ConVars.Run( call.String( 2 ) );
			return call.Return();
		} );
		api.Add( "Player:ChatPrint", call =>
		{
			if ( call.Entity( 1 ) == lua.LocalPlayer )
				lua.Screen.AddChat( [new ChatPiece( call.Runtime.ToText( call.Any( 2 ) ), null )] );

			return call.Return();
		} );
		api.Add( "Player:PrintMessage", call =>
		{
			var place = (TextPlace)call.Integer( 2 );

			if ( place == TextPlace.Talk )
				lua.Screen.AddChat( [new ChatPiece( call.String( 3 ), null )] );
			else
				lua.Print( call.String( 3 ) + "\n" );

			return call.Return();
		} );
	}

	// adds what a player's body can be told to do
	private static void AddGestures( ClientLua lua )
	{
		void Play( string address, Func<LuaCall, PlayerGesture?> choose )
		{
			lua.Api.Add( address, call =>
			{
				if ( call.Entity( 1 ).Source is { } source && choose( call ) is { } gesture )
					lua.World.PlayGesture( source, gesture );

				return call.Return();
			} );
		}

		Play( "Player:DoAttackEvent", _ => PlayerGesture.AttackPrimary );
		Play( "Player:DoSecondaryAttack", _ => PlayerGesture.AttackSecondary );
		Play( "Player:DoReloadEvent", _ => PlayerGesture.Reload );
		Play( "Entity:SetAnimation", call => call.Integer( 2 ) switch
		{
			PLAYER_JUMP => PlayerGesture.Jump,
			PLAYER_ATTACK => PlayerGesture.AttackPrimary,
			PLAYER_RELOAD => PlayerGesture.Reload,
			_ => null
		} );
	}

	// changes what part of the world a player sees over some seconds, where 0 is as much as usual
	private static void SetFieldOfView( ClientLua lua, LuaEntity player, double field, double seconds )
	{
		player.Set( "m_iFOVStart", lua.World.Eyes.FieldOfView, lua.Api.Command );
		player.Set( "m_flFOVTime", lua.Time, lua.Api.Command );
		player.Set( "m_flFOVRate", seconds, lua.Api.Command );
		player.Set( "m_iFOV", field, lua.Api.Command );
	}

	// adds what is held on the player's keyboard, as the commands sent to the server have it
	private static void AddKeys( ClientLua lua )
	{
		var api = lua.Api;
		api.Add( "Player:KeyDown", call => call.Return( IsHeld( lua, call.Entity( 1 ), (PlayerButtons)call.Integer( 2 ) ) ) );
		api.Add( "Player:KeyDownLast", call => call.Return( call.Entity( 1 ) == lua.LocalPlayer && (lua.LastButtons & (PlayerButtons)call.Integer( 2 )) != 0 ) );
		api.Add( "Player:KeyPressed", call => call.Return( call.Entity( 1 ) == lua.LocalPlayer && (lua.Buttons & ~lua.LastButtons & (PlayerButtons)call.Integer( 2 )) != 0 ) );
		api.Add( "Player:KeyReleased", call => call.Return( call.Entity( 1 ) == lua.LocalPlayer && (~lua.Buttons & lua.LastButtons & (PlayerButtons)call.Integer( 2 )) != 0 ) );
	}

	private static void AddHulls( LuaApi api )
	{
		foreach ( var (name, high) in new[] { ("Hull", HULL_HIGH), ("HullDuck", DUCKED_HIGH) } )
		{
			api.Add( $"Player:Get{name}", call =>
			{
				var variables = call.Entity( 1 ).Variables;
				return call.Return( VectorApi.Make( api, variables.GetValueOrDefault( $"{name}Low" ).Reference is LuaVector low ? low.Value : HULL_LOW ), VectorApi.Make( api, variables.GetValueOrDefault( $"{name}High" ).Reference is LuaVector top ? top.Value : high ) );
			} );
			api.Add( $"Player:Set{name}", call =>
			{
				call.Entity( 1 ).Set( $"{name}Low", VectorApi.Make( api, call.Vector( 2 ) ) );
				call.Entity( 1 ).Set( $"{name}High", VectorApi.Make( api, call.Vector( 3 ) ) );
				return call.Return();
			} );
		}

		api.Add( "Player:ResetHull", call =>
		{
			foreach ( var name in new[] { "HullLow", "HullHigh", "HullDuckLow", "HullDuckHigh" } )
			{
				call.Entity( 1 ).Forget( name );
			}

			return call.Return();
		} );
	}

	public static IEnumerable<LuaEntity> GetAll( ClientLua lua )
	{
		return Enumerable.Range( 1, Math.Max( lua.Client.MaxPlayers, 0 ) ).Select( lua.Entities.FindIndex ).Where( entity => entity.IsValid && entity.Kind == "Player" );
	}

	// returns the values as a lua list
	public static LuaTable ToList( IEnumerable<LuaEntity> entities )
	{
		var list = new LuaTable();

		foreach ( var entity in entities )
		{
			list.Add( entity );
		}

		return list;
	}

	// returns a number the server keeps for the scoreboard
	private static double GetScore( ClientLua lua, LuaEntity player, string property )
	{
		return lua.Client.Entities.All.FirstOrDefault( entity => entity.Class.FindSlot( RESOURCE_PROPERTY ) >= 0 )?.GetInt( $"{property}.{player.Index:000}" ) ?? 0;
	}

	public static int GetAmmo( LuaEntity player, int type )
	{
		return type < 0 ? 0 : (int)EntityApi.GetNumber( player, $"m_iAmmo.{type:000}" );
	}

	private static IEnumerable<LuaEntity> GetWeapons( ClientLua lua, LuaEntity player )
	{
		for ( var i = 0; i < MAX_WEAPONS; i++ )
		{
			if ( EntityApi.GetHandle( lua, player, $"m_hMyWeapons.{i:000}" ) is { IsValid: true } weapon )
				yield return weapon;
		}
	}

	private static LuaEntity FindWeapon( ClientLua lua, LuaCall call )
	{
		var name = call.String( 2 );
		return GetWeapons( lua, call.Entity( 1 ) ).FirstOrDefault( weapon => weapon.ClassName == name );
	}

	private static LuaEntity FindUser( ClientLua lua, int id )
	{
		return GetAll( lua ).FirstOrDefault( player => FindInfo( lua, player )?.UserId == id ) ?? lua.Entities.Null;
	}

	private static PlayerInfo FindInfo( ClientLua lua, LuaEntity player )
	{
		return lua.Client.GetPlayer( player.Index );
	}

	private static bool IsBot( ClientLua lua, LuaEntity player )
	{
		return FindInfo( lua, player )?.NetworkId == "BOT";
	}

	private static bool IsHeld( ClientLua lua, LuaEntity player, PlayerButtons buttons )
	{
		return player == lua.LocalPlayer && (lua.Buttons & buttons) != 0;
	}

	private static string Cut( string text )
	{
		return text.Length > MAX_INFO ? text[..MAX_INFO] : text;
	}
}
