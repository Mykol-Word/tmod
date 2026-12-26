using System;
using System.Globalization;

// everything gmod's lua plays and changes sounds with
public sealed class SoundApi
{
	private const int PATCH = 30;
	private const int CHANNEL = 38;
	private const int LOCAL_PLAYER = -1;
	private const int INTERFACE = -2;
	private const int FAILED_ID = 2;
	private const string FAILED_NAME = "BASS_ERROR_FILEOPEN";
	private const int MAX_SAMPLES = 44100 * 120;
	private const int NO_LOOP = -1;
	private const float LOW_PITCH = 95;
	private const float HIGH_PITCH = 120;
	private const string SOUND_FOLDER = "sound/";

	// what gmod calls the states of a channel
	private const int STOPPED = 0;
	private const int PLAYING = 1;
	private const int PAUSED = 2;

	private static readonly int[] RATES = [11025, 22050, 44100];

	private readonly ClientLua lua;
	private readonly Dictionary<string, SoundScript> scripts = new( StringComparer.OrdinalIgnoreCase );
	private readonly HashSet<LuaSoundPatch> patches = new();
	private readonly List<LuaAudio> channels = new();
	private readonly Dictionary<int, LuaSoundPatch> loops = new();
	private int last_loop;
	private const int SAMPLES_A_SECOND = 44100;
	private const int BITS_A_SAMPLE = 16;
	private const int KILOBITS_A_SECOND = 128;

	public SoundApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;

		void Do( string address, Action<LuaCall> action )
		{
			api.Add( address, call =>
			{
				action( call );
				return call.Return();
			} );
		}

		Do( "sound.Add", call => Add( call.Table( 1 ) ) );
		Do( "sound.Generate", Generate );
		Do( "sound.AddSoundOverrides", call => AddOverrides( call.String( 1 ) ) );
		api.Add( "sound.GetTable", call => call.Return( MakeList( scripts.Keys ) ) );
		api.Add( "sound.GetProperties", call => call.Return( scripts.TryGetValue( call.String( 1 ), out var script ) ? Describe( script ) : LuaValue.Nil ) );
		Do( "surface.PlaySound", call => Play( new SoundRequest( call.String( 1 ) ) ) );
		Do( "chat.PlaySound", _ => { } );
		Do( "sound.Play", call => Play( new SoundRequest( call.String( 1 ) )
		{
			Position = call.Vector( 2 ),
			Level = (float)call.Number( 3, SoundScript.NORMAL_LEVEL ),
			Pitch = (float)call.Number( 4, SoundScript.NORMAL_PITCH ),
			Volume = (float)call.Number( 5, 1 )
		} ) );
		Do( "Global.EmitSound", call => EmitAt( call, call.String( 1 ) ) );
		Do( "Global.EmitSentence", call => EmitAt( call, $"sentence/{call.String( 1 )}" ) );
		Do( "Entity:EmitStepSound", call => Play( new SoundRequest( $"Default.Step{(call[2].IsTrue ? "Left" : "Right")}" ) { Source = call.Entity( 1 ), Volume = (float)call.Number( 3, 1 ) } ) );
		Do( "Entity:EmitSound", call => Play( new SoundRequest( call.String( 2 ) )
		{
			Source = call.Entity( 1 ),
			Level = (float)call.Number( 3, SoundScript.NORMAL_LEVEL ),
			Pitch = (float)call.Number( 4, SoundScript.NORMAL_PITCH ),
			Volume = (float)call.Number( 5, 1 ),
			Channel = call.Integer( 6, 0 )
		} ) );
		Do( "Entity:StopSound", call =>
		{
			foreach ( var file in Find( call.String( 2 ) ).Files )
			{
				lua.World.StopSound( file, call.Entity( 1 ) );
			}
		} );
		api.Add( "Global.SoundDuration", call => call.Return( lua.World.GetSoundLength( Find( call.String( 1 ) ).Files[0] ) ) );

		api.Add( "Global.CreateSound", call => call.Return( MakePatch( call.Entity( 1 ), call.String( 2 ) ) ) );
		api.Add( "Entity:StartLoopingSound", call =>
		{
			var patch = MakePatch( call.Entity( 1 ), call.String( 2 ) );
			patch.Play( lua, 1, SoundScript.NORMAL_PITCH );
			loops[last_loop] = patch;
			return call.Return( last_loop++ );
		} );
		Do( "Entity:StopLoopingSound", call =>
		{
			if ( loops.Remove( call.Integer( 2 ), out var patch ) )
				patch.Stop();
		} );

		AddPatches( api, Do );
		AddChannels( api, Do );
		api.Add( "sound.PlayFile", call => OpenChannel( call, false ) );
		api.Add( "sound.PlayURL", call => OpenChannel( call, true ) );
	}

	// moves sounds on that are changing
	public void Update()
	{
		foreach ( var patch in patches )
		{
			patch.Update( lua.Time );
		}

		patches.RemoveWhere( patch => !patch.IsPlaying );
	}

	// stops everything lua plays
	public void Stop()
	{
		foreach ( var patch in patches )
		{
			patch.Stop();
		}

		foreach ( var channel in channels )
		{
			channel.Sound.Stop();
		}
	}

	private void AddPatches( LuaApi api, Action<string, Action<LuaCall>> add )
	{
		api.AddClass( "CSoundPatch", PATCH );

		void AddPatch( string name, Action<LuaCall, LuaSoundPatch> action )
		{
			add( $"CSoundPatch:{name}", call => action( call, call.Object<LuaSoundPatch>( 1, "CSoundPatch" ) ) );
		}

		void Get( string name, Func<LuaSoundPatch, LuaValue> get )
		{
			api.Add( $"CSoundPatch:{name}", call => call.Return( get( call.Object<LuaSoundPatch>( 1, "CSoundPatch" ) ) ) );
		}

		AddPatch( "Play", ( _, patch ) => Start( patch, SoundScript.Pick( patch.Script.Volume ), SoundScript.Pick( patch.Script.Pitch ) ) );
		AddPatch( "PlayEx", ( call, patch ) => Start( patch, (float)call.Number( 2 ), (float)call.Number( 3 ) ) );
		AddPatch( "Stop", ( _, patch ) => patch.Stop() );
		AddPatch( "ChangeVolume", ( call, patch ) => patch.ChangeVolume( lua.Time, (float)call.Number( 2 ), call.Number( 3, 0 ) ) );
		AddPatch( "ChangePitch", ( call, patch ) => patch.ChangePitch( lua.Time, (float)call.Number( 2 ), call.Number( 3, 0 ) ) );
		AddPatch( "FadeOut", ( call, patch ) => patch.FadeOut( lua.Time, call.Number( 2 ) ) );
		AddPatch( "SetSoundLevel", ( call, patch ) => patch.Level = (float)call.Number( 2 ) );
		AddPatch( "SetDSP", ( call, patch ) => patch.Effect = call.Integer( 2 ) );
		Get( "GetSoundLevel", patch => patch.Level );
		Get( "GetDSP", patch => patch.Effect );
		Get( "GetSoundName", patch => patch.Script.Name );
		Get( "GetVolume", patch => patch.GetVolume( lua.Time ) );
		Get( "GetPitch", patch => patch.GetPitch( lua.Time ) );
		Get( "IsPlaying", patch => patch.IsPlaying );
	}

	private void AddChannels( LuaApi api, Action<string, Action<LuaCall>> add )
	{
		api.AddClass( "IGModAudioChannel", CHANNEL );

		void Set( string name, Action<LuaCall, LuaAudio> action )
		{
			add( $"IGModAudioChannel:{name}", call => action( call, call.Object<LuaAudio>( 1, "IGModAudioChannel" ) ) );
		}

		void Get( string name, Func<LuaAudio, LuaValue> get )
		{
			api.Add( $"IGModAudioChannel:{name}", call => call.Return( get( call.Object<LuaAudio>( 1, "IGModAudioChannel" ) ) ) );
		}

		Set( "Play", ( _, audio ) => audio.Sound.IsPaused = false );
		Set( "Pause", ( _, audio ) => audio.Sound.IsPaused = true );
		Set( "Stop", ( _, audio ) =>
		{
			audio.IsStopped = true;
			audio.Sound.Stop();
		} );
		Set( "SetVolume", ( call, audio ) => audio.Sound.Volume = (float)call.Number( 2 ) );
		Set( "SetPlaybackRate", ( call, audio ) => audio.Sound.Pitch = (float)call.Number( 2 ) );
		Set( "SetTime", ( call, audio ) => audio.Sound.Time = call.Number( 2 ) );
		Set( "SetPos", ( call, audio ) => audio.Sound.Position = call.Vector( 2 ) );
		Set( "SetPan", ( call, audio ) => audio.Pan = (float)call.Number( 2 ) );
		Set( "EnableLooping", ( call, audio ) => audio.Sound.IsLooping = call[2].IsTrue );
		Set( "Set3DFadeDistance", ( call, audio ) => audio.Reach = ((float)call.Number( 2 ), (float)call.Number( 3 )) );
		Get( "GetVolume", audio => audio.Sound.Volume );
		Get( "GetPlaybackRate", audio => audio.Sound.Pitch );
		Get( "GetTime", audio => audio.Sound.Time );
		Get( "GetLength", audio => audio.IsOnline && audio.Sound.Length <= 0 ? -1 : audio.Sound.Length );
		Get( "GetPos", audio => VectorApi.Make( api, audio.Sound.Position ) );
		Get( "GetPan", audio => audio.Pan );
		Get( "GetState", audio => !audio.IsValid ? STOPPED : audio.Sound.IsPaused ? PAUSED : PLAYING );
		Get( "GetFileName", audio => audio.Name );
		Get( "IsValid", audio => audio.IsValid );
		Get( "IsLooping", audio => audio.Sound.IsLooping );
		Get( "IsOnline", audio => audio.IsOnline );
		Get( "Is3D", audio => audio.HasPlace );
		Set( "Set3DCone", ( _, _ ) => { } );
		Set( "Set3DEnabled", ( _, _ ) => { } );
		Get( "Get3DEnabled", audio => audio.HasPlace );
		Get( "GetBufferedTime", audio => audio.Sound.Length );
		Get( "GetSamplingRate", _ => SAMPLES_A_SECOND );
		Get( "GetBitsPerSample", _ => BITS_A_SAMPLE );
		Get( "GetAverageBitRate", _ => KILOBITS_A_SECOND );

		// what files say about themselves is not read
		foreach ( var name in new[] { "HTTP", "ID3", "MP4", "Meta", "OGG", "Vendor", "WMA" } )
		{
			Get( $"GetTags{name}", _ => LuaValue.Nil );
		}

		api.Add( "IGModAudioChannel:Get3DCone", call => call.Return( 360, 360, 1 ) );
		Get( "IsBlockStreamed", audio => audio.IsOnline );
		api.Add( "IGModAudioChannel:Get3DFadeDistance", call =>
		{
			var (near, far) = call.Object<LuaAudio>( 1, "IGModAudioChannel" ).Reach;
			return call.Return( near, far );
		} );
		api.Add( "IGModAudioChannel:GetLevel", call =>
		{
			var level = call.Object<LuaAudio>( 1, "IGModAudioChannel" ).Sound.Level;
			return call.Return( level, level );
		} );
		api.Add( "IGModAudioChannel:FFT", call =>
		{
			var spectrum = call.Object<LuaAudio>( 1, "IGModAudioChannel" ).Sound.Spectrum;
			var table = call.Table( 2 );

			// each step asks for twice as many, starting at 128 for 256 samples
			var count = 128 << Math.Clamp( call.Integer( 3 ), 0, 7 );

			for ( var i = 0; i < count; i++ )
			{
				table.Set( i + 1, spectrum.Count == 0 ? 0 : spectrum[i * spectrum.Count / count] );
			}

			return call.Return( count );
		} );
	}

	// plays a sound, by its file or the name of a script about it and then as loud as that says times a number
	public void Play( SoundRequest request, float loudness = 1 )
	{
		var script = scripts.GetValueOrDefault( request.Path );
		var sound = script is null ? request : request with
		{
			Path = script.Files[Random.Shared.Next( script.Files.Count )],
			Level = script.Level,
			Volume = SoundScript.Pick( script.Volume ) * loudness,
			Pitch = SoundScript.Pick( script.Pitch ),
			Channel = script.Channel
		};

		if ( request.Source is not null && !Change( ref sound, request.Path ) )
			return;

		lua.World.PlaySound( sound );

		if ( script is not null )
			lua.World.ShowSoundCaption( script.Name, sound.Path );
	}

	// returns one of the files a sound can be
	public string Pick( string name )
	{
		var files = Find( name ).Files;
		return files[Random.Shared.Next( files.Count )];
	}

	// lets scripts change a sound something makes, returning false if they do not want it to be heard
	private bool Change( ref SoundRequest sound, string name )
	{
		var data = new LuaTable
		{
			["SoundName"] = sound.Path,
			["OriginalSoundName"] = name,
			["SoundTime"] = 0,
			["DSP"] = 0,
			["SoundLevel"] = sound.Level,
			["Pitch"] = sound.Pitch,
			["Flags"] = 0,
			["Channel"] = sound.Channel,
			["Volume"] = sound.Volume,
			["Entity"] = sound.Source,
			["Ambient"] = false
		};

		if ( sound.Position is { } place )
			data["Pos"] = VectorApi.Make( lua.Api, place );

		var answer = lua.RunHook( "EntityEmitSound", data );

		if ( !answer.IsTrue )
			return answer.IsNil;

		float Read( string key, float standard )
		{
			return data[key].TryNumber( out var number ) ? (float)number : standard;
		}

		sound = sound with
		{
			Path = data["SoundName"].String?.Text ?? sound.Path,
			Level = Read( "SoundLevel", sound.Level ),
			Pitch = Read( "Pitch", sound.Pitch ),
			Volume = Read( "Volume", sound.Volume ),
			Channel = (int)Read( "Channel", sound.Channel ),
			Source = data["Entity"].Reference as LuaEntity ?? sound.Source,
			Position = data["Pos"].Reference is LuaVector moved ? moved.Value : sound.Position
		};
		return true;
	}

	private void EmitAt( LuaCall call, string name )
	{
		var index = call.Integer( 3, 0 );
		var source = index > 0 ? lua.Entities.FindIndex( index ) : index == LOCAL_PLAYER ? lua.LocalPlayer : null;

		Play( new SoundRequest( name )
		{
			Position = index == INTERFACE ? null : call.Vector( 2 ),
			Source = source is { IsValid: true } ? source : null,
			Channel = call.Integer( 4, 0 ),
			Volume = (float)call.Number( 5, 1 ),
			Level = (float)call.Number( 6, SoundScript.NORMAL_LEVEL ),
			Pitch = (float)call.Number( 8, SoundScript.NORMAL_PITCH )
		} );
	}

	private LuaSoundPatch MakePatch( LuaEntity entity, string name )
	{
		var script = Find( name );
		return new LuaSoundPatch { Entity = entity, Script = script, Level = script.Level, Meta = lua.Api.GetClass( "CSoundPatch" ) };
	}

	private void Start( LuaSoundPatch patch, float volume, float pitch )
	{
		patch.Play( lua, volume, pitch );
		patches.Add( patch );
	}

	// makes a sound of the samples in text or a list, or that a function gives one by one
	private void Generate( LuaCall call )
	{
		var (rate, source) = (call.Integer( 2 ), call.Any( 4 ));
		var count = (int)Math.Clamp( rate * call.Number( 3 ), 0, MAX_SAMPLES );

		if ( !RATES.Contains( rate ) )
			throw new LuaException( "sound.Generate: the sample rate must be 11025, 22050 or 44100" );

		var samples = new short[count];

		for ( var i = 0; i < count; i++ )
		{
			if ( source.String?.Text is { } binary )
			{
				if ( i * 2 + 1 >= binary.Length )
					break;

				samples[i] = (short)(binary[i * 2] | binary[i * 2 + 1] << 8);
				continue;
			}

			var sample = source.Table is { } table ? table[i + 1] : lua.Runtime.Call( source, i );
			samples[i] = (short)(Math.Clamp( sample.TryNumber( out var number ) ? number : 0, -1, 1 ) * short.MaxValue);
		}

		lua.World.MakeSound( call.String( 1 ), samples, rate, call.Integer( 5, NO_LOOP ) );
	}

	private SoundScript Find( string name )
	{
		return scripts.GetValueOrDefault( name ) ?? SoundScript.ForFile( name );
	}

	// opens a file or stream, telling a function what came of it
	private int OpenChannel( LuaCall call, bool is_online )
	{
		var path = call.String( 1 );
		var flags = call.String( 2, "" ).Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		var callback = call[3];
		var has_place = flags.Contains( "3d" );
		var file = !is_online && path.StartsWith( SOUND_FOLDER, StringComparison.OrdinalIgnoreCase ) ? path[SOUND_FOLDER.Length..] : path;
		var sound = lua.World.OpenSound( file, is_online, has_place );
		var audio = sound is null ? null : new LuaAudio { Sound = sound, Name = path, IsOnline = is_online, HasPlace = has_place, Meta = lua.Api.GetClass( "IGModAudioChannel" ) };

		if ( audio is not null )
		{
			sound.IsPaused = flags.Contains( "noplay" );
			channels.RemoveAll( other => !other.IsValid );
			channels.Add( audio );
		}

		lua.RunLater( () =>
		{
			if ( callback.IsNil )
				return;

			if ( audio is null )
				lua.Call( callback, LuaValue.Nil, FAILED_ID, FAILED_NAME );
			else
				lua.Call( callback, audio );
		} );
		return call.Return();
	}

	// takes in gmod's own sound scripts, each as a name, a channel, how far it carries, how loud and high it is, and files
	public void AddStock( string text )
	{
		foreach ( var line in text.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ) )
		{
			var part = line.Split( ' ' );
			scripts[part[0]] = new SoundScript( part[0], part[5..], (int)ReadRange( part[1], 0 ).Low, ReadRange( part[2], SoundScript.NORMAL_LEVEL ).Low, ReadRange( part[3], 1 ), ReadRange( part[4], SoundScript.NORMAL_PITCH ) );
		}
	}

	// takes in a sound script from lua
	private void Add( LuaTable data )
	{
		(float, float) Read( string key, float standard )
		{
			if ( data[key].Table is { } range )
				return (range[1].TryNumber( out var low ) ? (float)low : standard, range[2].TryNumber( out var high ) ? (float)high : standard);

			var number = data[key].TryNumber( out var single ) ? (float)single : standard;
			return (number, number);
		}

		if ( data["name"].String?.Text is not { } name )
			return;

		var files = data["sound"].Table is { } list ? Enumerable.Range( 1, list.Length ).Select( i => list[i].String?.Text ).Where( file => file is not null ).ToList() : [data["sound"].String?.Text ?? ""];

		if ( files.Count > 0 )
			scripts[name] = new SoundScript( name, files, (int)Read( "channel", 0 ).Item1, Read( "level", SoundScript.NORMAL_LEVEL ).Item1, Read( "volume", 1 ), ReadPitch( data, Read ) );
	}

	private static (float, float) ReadPitch( LuaTable data, Func<string, float, (float, float)> read )
	{
		var (low, high) = read( "pitch", SoundScript.NORMAL_PITCH );
		return (data["pitchstart"].IsNil ? low : read( "pitchstart", low ).Item1, data["pitchend"].IsNil ? high : read( "pitchend", high ).Item1);
	}

	// takes in the sound scripts of one of source's files about them
	private void AddOverrides( string path )
	{
		if ( lua.Files.Read( path ) is not { } contents )
		{
			lua.Warn( $"there are no sound scripts at {path}" );
			return;
		}

		foreach ( var script in KeyValues.Parse( LuaText.Decode( contents ) ).Children )
		{
			var files = script.Children.SelectMany( child => child.Children.Count > 0 && child.Name.Equals( "rndwave", StringComparison.OrdinalIgnoreCase ) ? child.Children : [child] ).Where( child => child.Name.Equals( "wave", StringComparison.OrdinalIgnoreCase ) ).Select( child => child.Value ).ToList();

			if ( files.Count > 0 )
				scripts[script.Name] = new SoundScript( script.Name, files, (int)ReadRange( script.Get( "channel" ), 0 ).Low, ReadRange( script.Get( "soundlevel" ), SoundScript.NORMAL_LEVEL ).Low, ReadRange( script.Get( "volume" ), 1 ), ReadRange( script.Get( "pitch" ), SoundScript.NORMAL_PITCH ) );
		}
	}

	// returns a value of a sound script file, like 95,105 or CHAN_WEAPON or SNDLVL_80dB
	private (float Low, float High) ReadRange( string text, float standard )
	{
		float Read( string part )
		{
			if ( float.TryParse( part, CultureInfo.InvariantCulture, out var number ) || float.TryParse( new string( part.Where( char.IsDigit ).ToArray() ), CultureInfo.InvariantCulture, out number ) )
				return number;

			return part switch
			{
				"PITCH_LOW" => LOW_PITCH,
				"PITCH_HIGH" => HIGH_PITCH,
				"SNDLVL_NONE" => 0,
				_ => lua.Runtime.Globals[part].TryNumber( out var constant ) ? (float)constant : standard
			};
		}

		var parts = text.Split( ',', StringSplitOptions.TrimEntries );
		return (Read( parts[0] ), Read( parts[^1] ));
	}

	private static LuaTable Describe( SoundScript script )
	{
		LuaValue Range( (float Low, float High) range )
		{
			return range.Low == range.High ? range.Low : MakeList( [range.Low, range.High] );
		}

		return new LuaTable
		{
			["name"] = script.Name,
			["channel"] = script.Channel,
			["level"] = script.Level,
			["volume"] = Range( script.Volume ),
			["pitch"] = Range( script.Pitch ),
			["sound"] = script.Files.Count == 1 ? script.Files[0] : MakeList( script.Files.Select( file => (LuaValue)file ) )
		};
	}

	private static LuaTable MakeList( IEnumerable<string> texts )
	{
		return MakeList( texts.Select( text => (LuaValue)text ) );
	}

	private static LuaTable MakeList( IEnumerable<LuaValue> values )
	{
		var list = new LuaTable();

		foreach ( var value in values )
		{
			list.Add( value );
		}

		return list;
	}
}
