using System;
using System.Text;
using System.Threading.Tasks;
using Vector = System.Numerics.Vector3;

// gmod's libraries for steam, achievements and other things around the game
public static class ServiceApi
{
	private const string WORKSHOP_PAGE = "https://steamcommunity.com/sharedfiles/filedetails/?id=";
	private const string WORKSHOP_FRONT = "https://steamcommunity.com/app/4000/workshop/";
	private const string ITEM_DETAILS = "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";
	private const string FORM = "application/x-www-form-urlencoded";
	private const string PRESETS = "presets.txt";
	private const int OK = 200;
	private const int TIMEOUT = 20;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		// adds functions that do nothing, and ones that always answer the same
		void AddIdle( params string[] names )
		{
			foreach ( var name in names )
			{
				api.Add( name, call => call.Return() );
			}
		}

		void AddFixed( LuaValue answer, params string[] names )
		{
			foreach ( var name in names )
			{
				api.Add( name, call => call.Return( answer ) );
			}
		}

		AddWorkshop( lua );

		api.Add( "gui.AddCaption", call =>
		{
			lua.World.ShowCaption( call.String( 1 ), (float)call.Number( 2 ) );
			return call.Return();
		} );

		// only the server moves held weapons, and spawn lists are those of the game itself
		AddIdle( "Entity:Weapon_SetActivity", "spawnmenu.PopulateFromTextFiles", "spawnmenu.SaveToTextFiles", "jit.attach" );
		AddPhysics( api );

		// achievements are gmod's own, on the player's account there
		AddIdle( [.. new[] { "BalloonPopped", "EatBall", "IncBaddies", "IncBystander", "IncGoodies", "Remover", "SpawnMenuOpen", "SpawnedNPC", "SpawnedProp", "SpawnedRagdoll" }.Select( name => $"achievements.{name}" )] );
		AddFixed( 0, "achievements.Count", "achievements.GetCount", "achievements.GetGoal" );
		AddFixed( "", "achievements.GetName", "achievements.GetDesc" );
		AddFixed( LuaValue.False, "achievements.IsAchieved" );

		// there is no camera that sees the player's body, no controller sticks and no recorded games
		AddFixed( LuaValue.False, "motionsensor.IsActive", "motionsensor.IsAvailable", "motionsensor.Start", "permissions.IsGranted" );
		AddIdle( "motionsensor.Stop", "motionsensor.GetSkeleton", "motionsensor.GetColourMaterial", "engine.VideoSettings", "menu.RecordFrame", "permissions.EnableVoiceChat" );
		AddFixed( 0, "input.GetAnalogValue", "engine.GetDemoPlaybackStartTick", "engine.GetDemoPlaybackTick", "engine.GetDemoPlaybackTotalTicks" );
		AddFixed( 1, "engine.GetDemoPlaybackTimeScale" );

		// the server is what holds these
		AddIdle( "Global.SetPhysConstraintSystem", "Global.PrecacheSentenceFile", "Global.DOFModeHack", "sound.SetActorGender", "Global.NamedColor", "input.TranslateAlias" );
		api.Add( "util.FilterText", call => call.Return( call.String( 1 ) ) );
		api.Add( "game.GetWindSpeed", call => call.Return( VectorApi.Make( api, Vector.Zero ) ) );
		api.Add( "Global.GetTimeoutInfo", call => call.Return( lua.Client.IsTimingOut, lua.Client.Silence ) );
		api.Add( "game.CleanUpMap", call =>
		{
			lua.RunHook( "PreCleanupMap" );
			lua.RunHook( "PostCleanupMap" );
			return call.Return();
		} );

		api.Add( "Global.LoadPresets", call => call.Return( ReadPresets( lua ) ) );
		api.Add( "Global.SavePresets", call =>
		{
			var all = ReadPresets( lua );
			var key = LuaValue.Nil;

			while ( call.Table( 1 ).Next( ref key, out var value ) )
			{
				all.Set( key, value );
			}

			lua.Settings.Write( PRESETS, Encoding.Latin1.GetBytes( Json.Write( all, false ) ) );
			return call.Return();
		} );
	}

	private static LuaTable ReadPresets( ClientLua lua )
	{
		return lua.Settings.Read( PRESETS ) is { } file && Json.Read( lua.Api, Encoding.Latin1.GetString( file ), false ) is { } known ? known : new LuaTable();
	}

	// adds what is known of steam's players and gmod's workshop
	private static void AddWorkshop( ClientLua lua )
	{
		var api = lua.Api;

		string FindName( string id )
		{
			return PlayerApi.GetAll( lua ).Select( player => lua.Client.GetPlayer( player.Index ) ).FirstOrDefault( player => player?.SteamId.ToString() == id )?.Name is { } name ? LuaText.ToBytes( name ) : "";
		}

		api.Add( "steamworks.GetPlayerName", call => call.Return( FindName( call.String( 1 ) ) ) );
		api.Add( "steamworks.RequestPlayerInfo", call =>
		{
			var (id, tell) = (call.String( 1 ), call[2]);

			if ( !tell.IsNil )
				lua.RunLater( () => lua.Call( tell, FindName( id ) ) );

			return call.Return();
		} );
		api.Add( "steamworks.IsSubscribed", call => call.Return( LuaValue.False ) );
		api.Add( "steamworks.ShouldMountAddon", call => call.Return( LuaValue.False ) );
		api.Add( "steamworks.ViewFile", call =>
		{
			lua.Screen.OpenUrl( WORKSHOP_PAGE + ReadId( call ) );
			return call.Return();
		} );
		api.Add( "steamworks.OpenWorkshop", call =>
		{
			lua.Screen.OpenUrl( WORKSHOP_FRONT );
			return call.Return();
		} );

		foreach ( var name in new[] { "FileInfo", "VoteInfo" } )
		{
			api.Add( $"steamworks.{name}", call =>
			{
				_ = Describe( lua, ReadId( call ), call[2] );
				return call.Return();
			} );
		}

		api.Add( "permissions.AskToConnect", call =>
		{
			lua.Screen.AskToConnect( LuaText.FromBytes( call.String( 1 ) ) );
			return call.Return();
		} );
	}

	// returns the number of a workshop item, or 0 if it is not one
	public static ulong ReadId( LuaCall call )
	{
		return ulong.TryParse( call.Runtime.ToText( call.Any( 1 ) ), out var id ) ? id : 0;
	}

	// asks steam what a workshop item is and tells lua on a later frame, with nothing if there is none
	private static async Task Describe( ClientLua lua, ulong id, LuaValue tell )
	{
		var answer = await lua.Fetch( new WebRequest( ITEM_DETAILS, "POST" )
		{
			Body = Encoding.Latin1.GetBytes( $"itemcount=1&publishedfileids[0]={id}" ),
			BodyType = FORM,
			Timeout = TimeSpan.FromSeconds( TIMEOUT )
		} );

		lua.RunLater( () => lua.Call( tell, answer.Code == OK ? ReadItem( lua, Encoding.Latin1.GetString( answer.Body ) ) : LuaValue.Nil ) );
	}

	private static LuaValue ReadItem( ClientLua lua, string text )
	{
		var list = Json.Read( lua.Api, text, true )?["response"].Table?["publishedfiledetails"].Table;

		if ( list?[1].Table is not { } item || item["title"].IsNil )
			return default;

		var tags = new List<string>();

		for ( var i = 1; item["tags"].Table?[i].Table is { } tag; i++ )
		{
			tags.Add( tag["tag"].String?.Text ?? "" );
		}

		lua.Addons.AddPicture( item["hcontent_preview"].String?.Text ?? "", item["preview_url"].String?.Text ?? "" );

		return new LuaTable
		{
			["id"] = item["publishedfileid"],
			["title"] = item["title"],
			["description"] = item["description"],
			["previewurl"] = item["preview_url"],
			["previewid"] = item["hcontent_preview"],
			["fileid"] = item["hcontent_file"],
			["owner"] = item["creator"],
			["created"] = item["time_created"],
			["updated"] = item["time_updated"],
			["banned"] = item["banned"].TryNumber( out var banned ) && banned != 0,
			["size"] = item["file_size"],
			["tags"] = string.Join( ',', tags ),
			["children"] = new LuaTable(),
			["installed"] = false,
			["disabled"] = false,
			["ownername"] = ""
		};
	}

	// adds settings of the physics, of which nothing that matters runs on this side
	private static void AddPhysics( LuaApi api )
	{
		var settings = new LuaTable
		{
			["LookAheadTimeObjectsVsObject"] = 0.5,
			["LookAheadTimeObjectsVsWorld"] = 1,
			["MaxCollisionChecksPerTimestep"] = 50000,
			["MaxCollisionsPerObjectPerTimestep"] = 10,
			["MaxVelocity"] = 4000,
			["MaxAngularVelocity"] = 7272.7280273438,
			["MinFrictionMass"] = 10,
			["MaxFrictionMass"] = 2500
		};
		api.Add( "physenv.GetPerformanceSettings", call => call.Return( settings ) );
		api.Add( "physenv.GetPhysicsPaused", call => call.Return( LuaValue.False ) );
		api.Add( "physenv.GetLastSimulationTime", call => call.Return( 0 ) );

		foreach ( var name in new[] { "SetPerformanceSettings", "SetPhysicsPaused", "SetAirDensity", "SetGravity", "SetTimeScale", "AddSurfaceData" } )
		{
			api.Add( $"physenv.{name}", call => call.Return() );
		}
	}
}
