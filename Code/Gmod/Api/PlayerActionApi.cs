using System;
using Vector = System.Numerics.Vector3;

// what gmod's lua has a player do: gestures, using, talking and what is in their hands
public static class PlayerActionApi
{
	private const int CUSTOM_GESTURE = 20;
	private const int CUSTOM_ACTIVITY = 22;
	private const int ATTACK_SLOT = 0;
	private const string TAUNT_END = "m_fGestureEndTime";
	private const string ASKED = "asked_taunt";
	private const string PLAYED = "played_taunt";
	private const string CLASS = "m_PlayerClass";
	private const string TOLD_CLASS = "told_class";

	// what players can type after "act"
	private static readonly Dictionary<string, string> TAUNTS = new()
	{
		["agree"] = "ACT_GMOD_GESTURE_AGREE",
		["becon"] = "ACT_GMOD_GESTURE_BECON",
		["bow"] = "ACT_GMOD_GESTURE_BOW",
		["cheer"] = "ACT_GMOD_TAUNT_CHEER",
		["dance"] = "ACT_GMOD_TAUNT_DANCE",
		["disagree"] = "ACT_GMOD_GESTURE_DISAGREE",
		["forward"] = "ACT_SIGNAL_FORWARD",
		["group"] = "ACT_SIGNAL_GROUP",
		["halt"] = "ACT_SIGNAL_HALT",
		["laugh"] = "ACT_GMOD_TAUNT_LAUGH",
		["muscle"] = "ACT_GMOD_TAUNT_MUSCLE",
		["pers"] = "ACT_GMOD_TAUNT_PERSISTENCE",
		["robot"] = "ACT_GMOD_TAUNT_ROBOT",
		["salute"] = "ACT_GMOD_TAUNT_SALUTE",
		["wave"] = "ACT_GMOD_GESTURE_WAVE",
		["zombie"] = "ACT_GMOD_GESTURE_TAUNT_ZOMBIE"
	};
	// what bodies do by themselves
	private static readonly HashSet<string> NATURAL = ["ACT_GMOD_NOCLIP_LAYER", "ACT_LAND"];

	private const float USE_REACH = 72;
	private const uint MASK_SOLID = 0x200400B;
	private const string FLASHLIGHT = "flashlight_colour";
	private const string MUTED = "is_muted";
	private const string SHOWS_BEAMS = "physgun_drawbeams";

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

		Do( "AnimResetGestureSlot", ( call, player ) =>
		{
			if ( call.Integer( 2 ) != ATTACK_SLOT && player.Source is { } source )
				lua.World.PlayGesture( source, null );
		} );

		// bodies move by themselves, and the server decides how players walk and what they are told
		foreach ( var name in new[] { "AnimRestartMainSequence", "AnimSetGestureSequence", "AnimSetGestureWeight", "AddVCDSequenceToGestureSlot", "StartSprinting", "StopSprinting", "StartWalking", "StopWalking", "SetSuppressPickupNotices", "SetCurrentViewOffset" } )
		{
			Do( name, ( _, _ ) => { } );
		}

		api.AddGet( "Player:IsSpeaking", player => lua.Voices.ContainsKey( player.Index ) );
		api.AddGet( "Player:IsVoiceAudible", player => player != lua.LocalPlayer && !IsMuted( player ) );
		api.AddGet( "Player:IsPlayingTaunt", player => lua.Time < EntityApi.GetNumber( player, TAUNT_END, false ) );
		api.Add( "util.IsPlayerSpeaking", call => lua.Voices.TryGetValue( call.Integer( 1 ), out var volume ) ? call.Return( true, volume ) : call.Return( false ) );
		api.AddGet( "Player:VoiceVolume", player => lua.Voices.GetValueOrDefault( player.Index ) );
		api.AddGet( "Player:IsMuted", player => IsMuted( player ) );
		api.AddGet( "Player:GetFlashlightColor", player => player.Variables.TryGetValue( FLASHLIGHT, out var colour ) ? colour : GlobalApi.MakeColour( lua, (255, 255, 255, 255) ) );
		api.AddGet( "Player:IsWorldClicking", player => player == lua.LocalPlayer && lua.Client.Commands.Input.Pointing is not null );
		api.AddGet( "Player:GetUseEntity", player => FindUsed( lua, player ) );
		lua.ConVars.AddCommand( "act", arguments => AskTaunt( lua, arguments.FirstOrDefault() ?? "" ) );
		api.AddGet( "Player:MotionSensorPos", _ => VectorApi.Make( api, Vector.Zero ) );
		api.Add( "Player:TranslateWeaponActivity", call => call.Return( Translate( lua, call.Entity( 1 ), call.Integer( 2 ) ) ) );
		api.Add( "Entity:Weapon_TranslateActivity", call => call.Return( Translate( lua, call.Entity( 1 ), call.Integer( 2 ) ) ) );
		api.AddGet( "NPC:GetActiveWeapon", npc => EntityApi.GetHandle( lua, npc, "m_hActiveWeapon" ) );
		api.Add( "Global.GetViewEntity", call => call.Return( EntityApi.GetHandle( lua, lua.LocalPlayer, "m_hViewEntity" ) is { IsValid: true } view ? view : lua.LocalPlayer ) );
	}

	private static void AskTaunt( ClientLua lua, string name )
	{
		if ( !TAUNTS.TryGetValue( name.ToLowerInvariant(), out var activity ) )
		{
			lua.Print( $"act: {string.Join( ", ", TAUNTS.Keys )}" );
			return;
		}

		lua.LocalPlayer.Set( ASKED, activity );
		lua.Client.SendCommand( $"act {name.ToLowerInvariant()}" );
	}

	// tells scripts about a physgun, returning false if they do not want its beam to be seen
	public static bool AllowsBeam( ClientLua lua, Entity owner, Entity weapon, bool is_on, Entity target )
	{
		if ( lua.ConVars.GetNumber( SHOWS_BEAMS ) == 0 )
			return false;

		var hit = VectorApi.Make( lua.Api, weapon.GetVector( "m_vHitPosLocal" ) );
		return lua.RunHook( "DrawPhysgunBeam", lua.Entities.Find( owner ), lua.Entities.Find( weapon ), is_on, target is null ? lua.Entities.Null : lua.Entities.Find( target ), 0, hit ) is { IsNil: true } or { IsTrue: true };
	}

	// tells scripts which class of the gamemode each player has, when that changes
	public static void FollowClasses( ClientLua lua )
	{
		// scripts that are told may make players come or go
		for ( var i = 0; i < lua.Entities.Players.Count; i++ )
		{
			var player = lua.Entities.Players[i];
			var number = EntityApi.GetNumber( player, CLASS );

			if ( number == EntityApi.GetNumber( player, TOLD_CLASS ) )
				continue;

			player.Set( TOLD_CLASS, number );
			lua.RunHook( "PlayerClassChanged", player, number );
		}
	}

	// starts the taunt the player asked for once the server allows it, as it only tells others which one it is
	public static void FollowTaunt( ClientLua lua )
	{
		var player = lua.LocalPlayer;
		var end = EntityApi.GetNumber( player, TAUNT_END, false );

		if ( end <= lua.Time || end == EntityApi.GetNumber( player, PLAYED ) || !player.Variables.TryGetValue( ASKED, out var asked ) )
			return;

		player.Set( PLAYED, end );
		PlayGesture( lua, player, asked.String.Text );
	}

	// returns true for what the engine plays by itself and not the gamemode, also for the player's own body
	public static bool IsCustom( int gesture )
	{
		return gesture is CUSTOM_GESTURE or CUSTOM_ACTIVITY;
	}

	// has a gamemode decide what a player's body does, as when the server says so
	public static void Animate( ClientLua lua, LuaEntity player, int gesture, int data )
	{
		lua.RunHook( "DoAnimationEvent", player, gesture, data );

		if ( IsCustom( gesture ) )
			PlayGesture( lua, player, data );
	}

	// plays the gesture that is nearest to one of gmod's activities
	private static void PlayGesture( ClientLua lua, LuaEntity player, int activity )
	{
		if ( SequenceApi.FindActivityName( lua, activity ) is { } name )
			PlayGesture( lua, player, name );
	}

	private static void PlayGesture( ClientLua lua, LuaEntity player, string name )
	{
		if ( player.Source is not { } source )
			return;

		if ( lua.Gestures.TryGetValue( name, out var gesture ) )
			lua.World.PlayGesture( source, gesture );
		else if ( name.Contains( "ATTACK" ) || name.Contains( "SHOOT" ) || name.Contains( "MELEE" ) )
			lua.World.PlayGesture( source, PlayerGesture.AttackPrimary );
		else if ( name.Contains( "RELOAD" ) )
			lua.World.PlayGesture( source, PlayerGesture.Reload );
		else if ( name.Contains( "JUMP" ) )
			lua.World.PlayGesture( source, PlayerGesture.Jump );
		else if ( !NATURAL.Contains( name ) )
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
