using System;

// how a sound is meant to be played, under a name scripts use for it
public sealed record SoundScript( string Name, IReadOnlyList<string> Files, int Channel, float Level, (float Low, float High) Volume, (float Low, float High) Pitch )
{
	private const int STATIC = 6;
	public const float NORMAL_LEVEL = 75;
	public const float NORMAL_PITCH = 100;

	// returns how a file is played that no script is about
	public static SoundScript ForFile( string file )
	{
		return new SoundScript( file, [file], STATIC, NORMAL_LEVEL, (1, 1), (NORMAL_PITCH, NORMAL_PITCH) );
	}

	// returns one of the values in a range
	public static float Pick( (float Low, float High) range )
	{
		return range.Low + (range.High - range.Low) * Random.Shared.NextSingle();
	}
}

// a sound on an entity that lua keeps to change while it plays
public sealed class LuaSoundPatch : LuaUserdata
{
	// a change that takes a while
	private sealed record Fade( float From, float To, double Start, double Seconds )
	{
		public float Get( double time )
		{
			return Seconds <= 0 ? To : float.Lerp( From, To, (float)Math.Clamp( (time - Start) / Seconds, 0, 1 ) );
		}

		public bool IsOver( double time )
		{
			return time >= Start + Seconds;
		}
	}

	private Fade volume = new( 1, 1, 0, 0 );
	private Fade pitch = new( SoundScript.NORMAL_PITCH, SoundScript.NORMAL_PITCH, 0, 0 );
	private bool is_ending;
	private IGameSound playing;

	public LuaEntity Entity { get; init; }
	public SoundScript Script { get; init; }
	public float Level { get; set; }
	public int Effect { get; set; }
	public bool IsPlaying => playing is { IsPlaying: true };

	public override string Kind => "CSoundPatch";

	public float GetVolume( double time )
	{
		return volume.Get( time );
	}

	public float GetPitch( double time )
	{
		return pitch.Get( time );
	}

	// starts the sound over at a volume from 0 to 1 and a pitch around 100
	public void Play( ClientLua lua, float volume, float pitch )
	{
		Stop();
		this.volume = new Fade( volume, volume, 0, 0 );
		this.pitch = new Fade( pitch, pitch, 0, 0 );
		var file = Script.Files[Random.Shared.Next( Script.Files.Count )];
		playing = lua.World.PlaySound( new SoundRequest( file ) { Source = Entity, Level = Level, Pitch = pitch, Volume = volume, Channel = Script.Channel } );
	}

	public void Stop()
	{
		playing?.Stop();
		playing = null;
		is_ending = false;
	}

	public void ChangeVolume( double time, float target, double seconds )
	{
		volume = new Fade( volume.Get( time ), target, time, seconds );
	}

	public void ChangePitch( double time, float target, double seconds )
	{
		pitch = new Fade( pitch.Get( time ), target, time, seconds );
	}

	public void FadeOut( double time, double seconds )
	{
		ChangeVolume( time, 0, seconds );
		is_ending = true;
	}

	// moves changes on that take a while
	public void Update( double time )
	{
		if ( playing is null )
			return;

		playing.Volume = volume.Get( time );
		playing.Pitch = pitch.Get( time ) / SoundScript.NORMAL_PITCH;

		if ( is_ending && volume.IsOver( time ) || !Entity.IsValid )
			Stop();
	}
}

// a file or stream lua plays by itself
public sealed class LuaAudio : LuaUserdata
{
	public IGameSound Sound { get; init; }
	public string Name { get; init; } = "";
	public bool IsOnline { get; init; }

	// true if it is heard from a place
	public bool HasPlace { get; init; }
	public bool IsStopped { get; set; }
	public float Pan { get; set; }
	public (float Near, float Far) Reach { get; set; } = (200, 1_000_000_000);

	public bool IsValid => !IsStopped && Sound.IsPlaying;

	public override string Kind => "IGModAudioChannel";
}
