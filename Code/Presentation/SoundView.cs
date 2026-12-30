using System;

// plays the sounds the server starts, and those gmod's client makes by itself
public sealed class SoundView : Component
{
	private const string HOLDER = "m_hOwner";
	private const int AUTO_CHANNEL = 0;
	private const int STATIC_CHANNEL = 6;
	private const int NORMAL_LEVEL = 75;
	private const float REFERENCE_LEVEL = 60f;

	// what is added to how far a sound carries if it was given as how fast it fades
	private const int COMPATIBLE = 256;
	private const float REFERENCE_DISTANCE = 36f;
	private const float QUIETEST = 0.01f;
	private const float MAX_DISTANCE = 30000f;

	private sealed record Playing( SoundCue Cue, string Path, SoundHandle Handle, float Volume, float Pitch );

	// a playing sound as lua changes it
	private sealed class ShownSound( Playing sound ) : IGameSound
	{
		private readonly SoundFile file = sound.Handle.SoundFile;

		public bool IsPlaying => sound.Handle.IsValid() && !sound.Handle.IsStopped;
		public bool IsLooping { get; set; }
		public double Length => file?.Duration ?? 0;
		public float Level => sound.Handle.Amplitude;
		public IReadOnlyList<float> Spectrum => [];

		public bool IsPaused
		{
			get => sound.Handle.Paused;
			set => sound.Handle.Paused = value;
		}

		public float Volume
		{
			get => sound.Handle.Volume / sound.Volume;
			set => sound.Handle.Volume = sound.Volume * value;
		}

		public float Pitch
		{
			get => sound.Handle.Pitch / sound.Pitch;
			set => sound.Handle.Pitch = sound.Pitch * value;
		}

		public System.Numerics.Vector3 Position
		{
			get => sound.Handle.Position;
			set => sound.Handle.Position = value;
		}

		public double Time
		{
			get => sound.Handle.Time;
			set => sound.Handle.Time = (float)value;
		}

		public void Stop()
		{
			sound.Handle.Stop();
		}
	}

	private readonly List<Playing> sounds = new();
	private readonly List<(RealTimeUntil Start, SoundCue Cue)> waiting = new();
	private readonly HashSet<string> logged = new();

	public WorldView World { get; set; }

	protected override void OnStart()
	{
		World.Client.OnSound += Take;
	}

	protected override void OnDestroy()
	{
		World.Client.OnSound -= Take;
		StopAll();
	}

	// stops everything that is playing
	public void StopAll()
	{
		foreach ( var sound in sounds )
		{
			sound.Handle.Stop();
		}
	}

	protected override void OnUpdate()
	{
		sounds.RemoveAll( sound => !sound.Handle.IsValid() );

		foreach ( var (_, cue) in waiting.Where( entry => entry.Start ).ToList() )
		{
			Start( cue );
		}

		waiting.RemoveAll( entry => entry.Start );
	}

	// plays a sound that belongs to the player, as servers expect their client to have done so itself
	public void PlayOwn( string path, float volume = 1 )
	{
		if ( Open( path ) is not { } handle )
			return;

		handle.Volume *= volume;
		PlayInHead( handle );
	}

	// plays a sound lua names, returning null if there is nothing to hear
	public IGameSound Play( SoundCue cue )
	{
		return Start( cue ) is { } playing ? new ShownSound( playing ) : null;
	}

	// plays one of the server's files for lua to control, returning null if it is not here
	public IGameSound Open( string path, bool has_place )
	{
		return World.Content.Sounds.Find( ContentSounds.Clean( path ) ) is null ? null : Play( new SoundCue { Path = path, Level = has_place ? NORMAL_LEVEL : 0 } );
	}

	// stops a sound lua names
	public void Stop( string name, int entity )
	{
		var path = ContentSounds.Clean( name );

		foreach ( var sound in sounds.Where( sound => sound.Cue.Entity == entity && sound.Path.Equals( path, StringComparison.OrdinalIgnoreCase ) ) )
		{
			sound.Handle.Stop();
		}
	}

	// returns how many seconds a sound takes, or 0 if it is not here
	public double GetLength( string name )
	{
		return World.Content.Sounds.Find( ContentSounds.Clean( name ) )?.Duration ?? 0;
	}

	// starts, changes or stops a sound the way the server says
	private void Take( SoundCue cue )
	{
		if ( cue.IsSentence )
			cue = cue with { Path = StandInSpeech.FindSentence( cue.Number ) ?? $"sentence {cue.Number}" };

		if ( (cue.Flags & (SoundFlags.Stop | SoundFlags.StopLooping)) != 0 )
			Stop( cue );
		else if ( (cue.Flags & (SoundFlags.ChangeVolume | SoundFlags.ChangePitch)) != 0 && FindAll( cue ) is { Count: > 0 } found )
			Change( found, cue );
		else if ( cue.Delay > 0 )
			waiting.Add( (cue.Delay, cue) );
		else
			Start( cue );
	}

	// plays a sound where a cue says, returning null if there is nothing to hear
	private Playing Start( SoundCue cue )
	{
		var name = cue.Path ?? World.Client.GetSoundName( cue.Number );
		var path = ContentSounds.Clean( name );

		// other channels only hold one sound at a time
		if ( cue.Channel != AUTO_CHANNEL && cue.Channel != STATIC_CHANNEL )
		{
			foreach ( var sound in sounds.Where( sound => sound.Cue.Entity == cue.Entity && sound.Cue.Channel == cue.Channel ) )
			{
				sound.Handle.Stop();
			}
		}

		if ( Open( path ) is not { } handle )
			return null;

		var playing = new Playing( cue, path, handle, handle.Volume, handle.Pitch );
		handle.Volume = playing.Volume * cue.Volume;
		handle.Pitch = playing.Pitch * cue.Pitch;
		handle.Position = cue.Origin;
		SetReach( handle, cue.Level );
		SoundSettings.Route( handle, name );
		sounds.Add( playing );

		if ( IsOwn( cue.Entity ) )
			PlayInHead( handle );
		else if ( cue.Entity > 0 && World.FindIndex( cue.Entity ) is { } view && view.Entity.IsVisible )
			Follow( handle, view.GameObject, view.SoundPlace );

		return playing;
	}

	// changes how loud and high sounds that are already playing are
	private static void Change( List<Playing> found, SoundCue cue )
	{
		foreach ( var sound in found )
		{
			if ( (cue.Flags & SoundFlags.ChangeVolume) != 0 )
				sound.Handle.Volume = sound.Volume * cue.Volume;

			if ( (cue.Flags & SoundFlags.ChangePitch) != 0 )
				sound.Handle.Pitch = sound.Pitch * cue.Pitch;
		}
	}

	// stops what a cue is about, even if it has not started yet
	private void Stop( SoundCue cue )
	{
		foreach ( var sound in FindAll( cue ) )
		{
			sound.Handle.Stop();
		}

		waiting.RemoveAll( entry => entry.Cue.Entity == cue.Entity && entry.Cue.Channel == cue.Channel && entry.Cue.Number == cue.Number );
	}

	// returns the playing sounds that a later cue means
	private List<Playing> FindAll( SoundCue cue )
	{
		var any_name = (cue.Flags & SoundFlags.IgnoreName) != 0;
		return sounds.Where( sound => sound.Handle.IsValid() && sound.Cue.Entity == cue.Entity && sound.Cue.Channel == cue.Channel && (any_name || sound.Cue.Number == cue.Number) ).ToList();
	}

	// returns a sound that has started playing, or null if there is nothing to hear
	private SoundHandle Open( string path )
	{
		if ( World.Content.Sounds.Find( path ) is { } file )
			return Sound.PlayFile( file );

		if ( !StandInSounds.Has( path ) )
			LogOnce( $"sound neither provided nor substituted: {path}" );

		return StandInSounds.Play( path );
	}

	// sets how far a sound carries, where a level of 0 is heard everywhere and walls make no difference
	public static void SetReach( SoundHandle handle, int level )
	{
		level %= COMPATIBLE;
		handle.ListenLocal = false;
		handle.OcclusionEnabled = false;
		handle.ReverbEnabled = false;
		handle.DistanceAttenuation = level > 0;
		handle.SpacialBlend = level > 0 ? 1 : 0;

		if ( level <= 0 )
			return;

		handle.FalloffMode = SoundFalloffMode.Physical;
		handle.MinDistance = MathF.Min( MAX_DISTANCE, REFERENCE_DISTANCE * MathF.Pow( 10, (level - REFERENCE_LEVEL) / 20 ) );
		handle.Distance = MathF.Min( MAX_DISTANCE, handle.MinDistance / QUIETEST );
	}

	// returns true for the player and what they carry, which source plays without a side
	private bool IsOwn( int entity )
	{
		if ( entity == World.Client.PlayerIndex )
			return true;

		return World.Client.Entities.Find( entity ) is { } found && found.Class.FindSlot( HOLDER ) >= 0 && Entity.GetIndex( found.GetInt( HOLDER ) ) == World.Client.PlayerIndex;
	}

	// has a sound heard equally on both sides, wherever the player looks
	private void PlayInHead( SoundHandle handle )
	{
		handle.ListenLocal = false;
		handle.SpacialBlend = 0;
		handle.DistanceAttenuation = false;
		Follow( handle, Scene.Camera.GameObject, Vector3.Zero );
	}

	private static void Follow( SoundHandle handle, GameObject target, Vector3 place )
	{
		handle.Parent = target;
		handle.LocalTransform = new global::Transform( place );
		handle.FollowParent = true;
	}

	private void LogOnce( string text )
	{
		if ( logged.Add( text ) )
			Log.Info( text );
	}
}
