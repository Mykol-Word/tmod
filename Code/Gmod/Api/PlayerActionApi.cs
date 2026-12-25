using System;
using Vector = System.Numerics.Vector3;

// what gmod's lua has a player do: gestures, using, talking and what is in their hands
public static class PlayerActionApi
{
	private const int CUSTOM_GESTURE = 20;
	private const float USE_REACH = 72;
	private const uint MASK_SOLID = 0x200400B;
	private const string FLASHLIGHT = "flashlight_colour";
	private const string MUTED = "is_muted";

	// returns true if the player does not want to hear another
	public static bool IsMuted( LuaEntity player )
	{
		return EntityApi.GetNumber( player, MUTED ) != 0;
	}

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		void Do( string name, Action<LuaCall, LuaEntity> action )
		{
			api.Add( $"Player:{name}", call =>
			{
				action( call, call.Entity( 1 ) );
				return call.Return();
			} );
		}

		Do( "AnimRestartGesture", ( call, player ) => PlayGesture( lua, player, call.Integer( 3 ) ) );
		Do( "DoAnimationEvent", ( call, player ) => Animate( lua, player, CUSTOM_GESTURE, call.Integer( 2 ) ) );
		Do( "DoCustomAnimEvent", ( call, player ) => Animate( lua, player, call.Integer( 2 ), call.Integer( 3 ) ) );
		Do( "SetMuted", ( call, player ) => player.Set( MUTED, call[2].IsTrue ? 1.0 : 0.0 ) );
		Do( "SetFlashlightColor", ( call, player ) => player.Set( FLASHLIGHT, call.Table( 2 ) ) );
		Do( "SetRenderAngles", ( call, player ) => player.Angles = call.Angle( 2 ) );
		Do( "ShowProfile", ( _, player ) => lua.Screen.OpenUrl( $"https://steamcommunity.com/profiles/{lua.Client.GetPlayer( player.Index )?.SteamId ?? 0}" ) );

		foreach ( var (name, property) in new[] { ("Hands", "m_Hands"), ("DrivingEntity", "m_Driving"), ("HoveredWidget", "m_HoveredWidget"), ("PressedWidget", "m_PressedWidget") } )
		{
			Do( $"Set{name}", ( call, player ) => player.Set( property, call[2].Reference as LuaEntity ?? lua.Entities.Null ) );
		}

		// bodies move by themselves, and the server decides how players walk and what they are told
		foreach ( var name in new[] { "AnimResetGestureSlot", "AnimRestartMainSequence", "AnimSetGestureSequence", "AnimSetGestureWeight", "AddVCDSequenceToGestureSlot", "StartSprinting", "StopSprinting", "StartWalking", "StopWalking", "SetSuppressPickupNotices", "SetCurrentViewOffset" } )
		{
			Do( name, ( _, _ ) => { } );
		}

		api.AddGet( "Player:IsSpeaking", player => lua.Voices.ContainsKey( player.Index ) );
		api.AddGet( "Player:IsVoiceAudible", player => player != lua.LocalPlayer && !IsMuted( player ) );
		api.AddGet( "Player:IsPlayingTaunt", _ => LuaValue.False );
		api.Add( "util.IsPlayerSpeaking", call => call.Return( lua.Voices.ContainsKey( call.Integer( 1 ) ) ) );
		api.AddGet( "Player:VoiceVolume", player => lua.Voices.GetValueOrDefault( player.Index ) );
		api.AddGet( "Player:IsMuted", player => IsMuted( player ) );
		api.AddGet( "Player:GetFlashlightColor", player => player.Variables.TryGetValue( FLASHLIGHT, out var colour ) ? colour : GlobalApi.MakeColour( lua, (255, 255, 255, 255) ) );
		api.AddGet( "Player:IsWorldClicking", player => player == lua.LocalPlayer && lua.Client.Commands.Input.Pointing is not null );
		api.AddGet( "Player:GetUseEntity", player => FindUsed( lua, player ) );
		api.AddGet( "Player:MotionSensorPos", _ => VectorApi.Make( api, Vector.Zero ) );
		api.Add( "Player:TranslateWeaponActivity", call => call.Return( Translate( lua, call.Entity( 1 ), call.Integer( 2 ) ) ) );
		api.Add( "Entity:Weapon_TranslateActivity", call => call.Return( Translate( lua, call.Entity( 1 ), call.Integer( 2 ) ) ) );
		api.AddGet( "NPC:GetActiveWeapon", npc => EntityApi.GetHandle( lua, npc, "m_hActiveWeapon" ) );
		api.Add( "Global.GetViewEntity", call => call.Return( EntityApi.GetHandle( lua, lua.LocalPlayer, "m_hViewEntity" ) is { IsValid: true } view ? view : lua.LocalPlayer ) );
	}

	// has a gamemode decide what a player's body does, as when the server says so
	public static void Animate( ClientLua lua, LuaEntity player, int gesture, int data )
	{
		lua.RunHook( "DoAnimationEvent", player, gesture, data );
	}

	// plays the gesture that is nearest to one of gmod's activities
	private static void PlayGesture( ClientLua lua, LuaEntity player, int activity )
	{
		if ( player.Source is not { } source || SequenceApi.FindActivityName( lua, activity ) is not { } name )
			return;

		if ( name.Contains( "ATTACK" ) || name.Contains( "SHOOT" ) || name.Contains( "MELEE" ) )
			lua.World.PlayGesture( source, PlayerGesture.AttackPrimary );
		else if ( name.Contains( "RELOAD" ) )
			lua.World.PlayGesture( source, PlayerGesture.Reload );
		else if ( name.Contains( "JUMP" ) )
			lua.World.PlayGesture( source, PlayerGesture.Jump );
		else
			lua.Api.ReportMissing( $"gesture {name}" );
	}

	private static LuaValue Translate( ClientLua lua, LuaEntity player, int activity )
	{
		var weapon = EntityApi.GetHandle( lua, player, "m_hActiveWeapon" );
		return weapon.IsValid && lua.Entities.CallScript( weapon, "TranslateActivity", activity ) is { IsNumber: true } own && own.Number >= 0 ? own : activity;
	}

	// returns what is right in front of a player, unless a script chooses something else
	private static LuaEntity FindUsed( ClientLua lua, LuaEntity player )
	{
		var (position, angles) = lua.GetEyes( player );
		var end = position + SourceMath.GetAxes( angles ).Forward * USE_REACH;
		var hit = lua.World.Trace( new TraceQuery( position, end, Vector.Zero, Vector.Zero, MASK_SOLID, false, entity => entity != player.Source ) );
		var found = hit.Entity is null ? lua.Entities.Null : lua.Entities.Find( hit.Entity );
		return lua.RunHook( "FindUseEntity", player, found ).Reference as LuaEntity ?? found;
	}
}
