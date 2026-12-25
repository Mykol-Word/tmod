using System;

// one animation of a model as lua asks about it
public sealed record SequenceInfo( string Name, string Activity, int Weight, float Seconds, bool IsLooping, IReadOnlyList<MdlEvent> Events );

// gmod's functions about the animations of models
public static class SequenceApi
{
	private const int NONE = -1;
	private const int FRAMES_A_SECOND = 30;
	private const string UNKNOWN = "Unknown";
	private const string ACTIVITY_PREFIX = "ACT_";
	private const string VIEW_MODELS = "m_hViewModel";
	private const string PLAYER_MODELS = "models/player/";

	// how long an animation takes when the model that has it is not here
	private const float UNKNOWN_SECONDS = 0.5f;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		IReadOnlyDictionary<int, SequenceInfo> GetAll( LuaCall call )
		{
			return Find( lua, call.Entity( 1 ) );
		}

		api.AddGet( "Entity:GetSequenceCount", entity => Find( lua, entity ).Count );
		api.Add( "Entity:GetSequenceName", call => call.Return( GetAll( call ).GetValueOrDefault( call.Integer( 2 ) )?.Name ?? UNKNOWN ) );
		api.Add( "Entity:LookupSequence", call =>
		{
			var found = FindName( GetAll( call ), call.String( 2 ) );
			return call.Return( found, found < 0 ? 0 : GetAll( call )[found].Seconds );
		} );
		api.Add( "Entity:GetSequenceActivity", call => call.Return( GetActivity( lua, GetAll( call ).GetValueOrDefault( call.Integer( 2 ) )?.Activity ) ) );
		api.Add( "Entity:GetSequenceActivityName", call => call.Return( GetAll( call ).GetValueOrDefault( call.Integer( 2 ) )?.Activity ?? "Not Found!" ) );
		api.AddGet( "Entity:GetSequenceList", entity =>
		{
			var list = new LuaTable();

			foreach ( var (index, sequence) in Find( lua, entity ) )
			{
				list.Set( index, sequence.Name );
			}

			return list;
		} );
		api.Add( "Entity:GetSequenceInfo", call => call.Return( GetAll( call ).GetValueOrDefault( call.Integer( 2 ) ) is { } sequence ? Describe( lua, sequence ) : LuaValue.Nil ) );
		api.Add( "Entity:SequenceDuration", call =>
		{
			var index = call.Integer( 2, GetCurrent( lua, call.Entity( 1 ) ) );
			return call.Return( GetAll( call ).GetValueOrDefault( index )?.Seconds ?? UNKNOWN_SECONDS );
		} );
		api.AddGet( "Entity:IsSequenceFinished", entity => EntityApi.GetNumber( GetAnimated( lua, entity ), "m_flCycle", false ) >= 1 );
		api.Add( "Entity:SelectWeightedSequence", call => call.Return( Pick( lua, GetAll( call ), call.Integer( 2 ), Random.Shared.NextDouble() ) ) );
		api.Add( "Entity:SelectWeightedSequenceSeeded", call => call.Return( Pick( lua, GetAll( call ), call.Integer( 2 ), SharedRandom.Get( call.Integer( 3 ), "SelectWeightedSequence", 0, 0, 1 ) ) ) );

		api.Add( "Entity:SelectWeightedSequenceFromModifiers", call => call.Return( Pick( lua, GetAll( call ), call.Integer( 2 ), 0 ) ) );
		api.Add( "Entity:FindTransitionSequence", call => call.Return( NONE ) );
		api.Add( "Entity:GetAnimInfo", call => call.Return( GetAll( call ).GetValueOrDefault( call.Integer( 2 ) ) is { } sequence ? new LuaTable
		{
			["label"] = sequence.Name,
			["fps"] = FRAMES_A_SECOND,
			["numframes"] = Math.Round( sequence.Seconds * FRAMES_A_SECOND ) + 1,
			["flags"] = sequence.IsLooping ? 1 : 0
		} : LuaValue.Nil ) );

		foreach ( var name in new[] { "ResetSequence", "SetSequence" } )
		{
			api.Add( $"Entity:{name}", call =>
			{
				var index = call[2].String is { } text && !call[2].IsNumber ? FindName( GetAll( call ), text.Text ) : call.Integer( 2 );
				Play( lua, call.Entity( 1 ), index, name == "ResetSequence" );
				return call.Return();
			} );
		}

		api.Add( "Entity:ResetSequenceInfo", call =>
		{
			call.Entity( 1 ).Set( "m_flPlaybackRate", 1.0, api.Command );
			return call.Return();
		} );
		api.Add( "Entity:FrameAdvance", call =>
		{
			Advance( lua, call.Entity( 1 ), call.Number( 2, lua.FrameTime ) );
			return call.Return();
		} );
		api.Add( "Entity:SendViewModelMatchingSequence", call =>
		{
			Play( lua, call.Entity( 1 ), call.Integer( 2 ), true );
			return call.Return();
		} );

		api.Add( "util.GetActivityIDByName", call => call.Return( GetActivity( lua, call.String( 1 ) ) ) );
		api.Add( "util.GetActivityNameByID", call => call.Return( FindActivityName( lua, call.Integer( 1 ) ) ?? LuaValue.Nil ) );
	}

	// starts one of an entity's animations that belong to an activity, returning false if its model has none
	public static bool PlayActivity( ClientLua lua, LuaEntity entity, int activity )
	{
		var index = Pick( lua, Find( lua, entity ), activity, Random.Shared.NextDouble() );

		if ( index < 0 )
			return false;

		Play( lua, entity, index, true );
		return true;
	}

	// returns one of the animations an entity's model has, or null
	public static SequenceInfo Get( ClientLua lua, LuaEntity entity, int index )
	{
		return index < 0 ? null : Find( lua, entity ).GetValueOrDefault( index );
	}

	// notes which animation an entity plays, without starting it over
	public static void Set( ClientLua lua, LuaEntity entity, int index )
	{
		if ( GetCurrent( lua, entity ) != index )
			Play( lua, entity, index, false );
	}

	// returns how long the animation that something plays takes
	public static float GetSeconds( ClientLua lua, LuaEntity entity )
	{
		return Find( lua, entity ).GetValueOrDefault( GetCurrent( lua, entity ) )?.Seconds ?? UNKNOWN_SECONDS;
	}

	// returns the hands and weapon the player at this computer sees, or NULL
	public static LuaEntity GetViewModel( ClientLua lua )
	{
		return GetViewModel( lua, lua.Viewer, 0 );
	}

	// returns one of the view models a player has, of which the first is the usual one, or NULL
	public static LuaEntity GetViewModel( ClientLua lua, LuaEntity player, int index )
	{
		if ( player.Source?.Get( VIEW_MODELS ).Object is not PropertyValue[] handles || index < 0 || index >= handles.Length )
			return lua.Entities.Null;

		return lua.Entities.FindHandle( handles[index].Int );
	}

	private static void Play( ClientLua lua, LuaEntity entity, int index, bool starts_over )
	{
		var animated = GetAnimated( lua, entity );
		animated.Set( "m_nSequence", (double)index, lua.Api.Command );

		if ( !starts_over )
			return;

		animated.Set( "m_flCycle", 0.0, lua.Api.Command );
		animated.Restarts++;
	}

	private static void Advance( ClientLua lua, LuaEntity entity, double seconds )
	{
		if ( Find( lua, entity ).GetValueOrDefault( GetCurrent( lua, entity ) ) is not { Seconds: > 0 } sequence )
			return;

		var cycle = EntityApi.GetNumber( entity, "m_flCycle", false ) + seconds * EntityApi.GetNumber( entity, "m_flPlaybackRate", false, 1 ) / sequence.Seconds;
		entity.Set( "m_flCycle", sequence.IsLooping ? cycle - Math.Floor( cycle ) : Math.Clamp( cycle, 0, 1 ) );
	}

	// returns what plays an entity's animations, which for the weapon in the player's hand is what they see of it
	private static LuaEntity GetAnimated( ClientLua lua, LuaEntity entity )
	{
		return entity.Kind == "Weapon" && lua.LocalPlayer.IsValid && EntityApi.GetHandle( lua, lua.LocalPlayer, "m_hActiveWeapon" ) == entity && GetViewModel( lua ) is { IsValid: true } view ? view : entity;
	}

	private static int GetCurrent( ClientLua lua, LuaEntity entity )
	{
		return (int)EntityApi.GetNumber( GetAnimated( lua, entity ), "m_nSequence" );
	}

	private static IReadOnlyDictionary<int, SequenceInfo> Find( ClientLua lua, LuaEntity entity )
	{
		var animated = GetAnimated( lua, entity );
		var own = lua.FindModel( animated )?.Sequences ?? new Dictionary<int, SequenceInfo>();
		return animated.Kind == "Player" || lua.GetModel( animated )?.StartsWith( PLAYER_MODELS, StringComparison.OrdinalIgnoreCase ) == true ? lua.Sequences.Join( own ) : own;
	}

	private static int FindName( IReadOnlyDictionary<int, SequenceInfo> sequences, string name )
	{
		return sequences.Where( pair => pair.Value.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) ).Select( pair => pair.Key ).DefaultIfEmpty( NONE ).First();
	}

	// returns one of the animations of an activity, where chance is from 0 to 1 and heavier ones are likelier
	private static int Pick( ClientLua lua, IReadOnlyDictionary<int, SequenceInfo> sequences, int activity, double chance )
	{
		var fitting = sequences.Where( pair => pair.Value.Activity.Length > 0 && GetActivity( lua, pair.Value.Activity ) == activity ).ToList();
		var left = chance * fitting.Sum( pair => Math.Max( pair.Value.Weight, 1 ) );

		foreach ( var (index, sequence) in fitting )
		{
			left -= Math.Max( sequence.Weight, 1 );

			if ( left <= 0 )
				return index;
		}

		return NONE;
	}

	private static int GetActivity( ClientLua lua, string name )
	{
		return name is { Length: > 0 } && lua.Runtime.Globals[name] is { IsNumber: true } number ? (int)number.Number : NONE;
	}

	// returns the name of an activity by its number, or null if there is none
	public static string FindActivityName( ClientLua lua, int activity )
	{
		if ( !lua.ActivityNames.TryGetValue( activity, out var name ) )
			lua.ActivityNames[activity] = name = ReadActivityName( lua, activity );

		return name;
	}

	private static string ReadActivityName( ClientLua lua, int activity )
	{
		var key = LuaValue.Nil;

		while ( lua.Runtime.Globals.Next( ref key, out var value ) )
		{
			if ( value.IsNumber && value.Number == activity && key.String?.Text is { } name && name.StartsWith( ACTIVITY_PREFIX ) )
				return name;
		}

		return null;
	}

	private static LuaTable Describe( ClientLua lua, SequenceInfo sequence )
	{
		return new LuaTable
		{
			["label"] = sequence.Name,
			["activity"] = GetActivity( lua, sequence.Activity ),
			["activityname"] = sequence.Activity,
			["actweight"] = sequence.Weight,
			["flags"] = sequence.IsLooping ? 1 : 0
		};
	}
}
