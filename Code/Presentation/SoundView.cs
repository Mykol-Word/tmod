using System;

// plays the sounds the server starts, and those gmod's client makes by itself
public sealed class SoundView : Component
{
	private const int AUTO_CHANNEL = 0;
	private const int STATIC_CHANNEL = 6;
	private const int NORMAL_LEVEL = 75;
	private const float REFERENCE_LEVEL = 60f;
	private const float REFERENCE_DISTANCE = 36f;
	private const float QUIETEST = 0.01f;
	private const float MAX_DISTANCE = 30000f;

	private sealed record Playing( SoundCue Cue, string Path, SoundHandle Handle, float Volume, float Pitch );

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
		SetReach( handle, NORMAL_LEVEL );
		Follow( handle, Scene.Camera.GameObject );
	}

	// plays a sound lua names
	public void Play( SoundCue cue )
	{
		Start( cue );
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
		{
			LogOnce( "spoken sentences are not supported" );
			return;
		}

		if ( (cue.Flags & (SoundFlags.Stop | SoundFlags.StopLooping)) != 0 )
			Stop( cue );
		else if ( (cue.Flags & (SoundFlags.ChangeVolume | SoundFlags.ChangePitch)) != 0 && FindAll( cue ) is { Count: > 0 } found )
			Change( found, cue );
		else if ( cue.Delay > 0 )
			waiting.Add( (cue.Delay, cue) );
		else
			Start( cue );
	}

	private void Start( SoundCue cue )
	{
		var path = ContentSounds.Clean( cue.Path ?? World.Client.GetSoundName( cue.Number ) );

		// other channels only hold one sound at a time
		if ( cue.Channel != AUTO_CHANNEL && cue.Channel != STATIC_CHANNEL )
		{
			foreach ( var sound in sounds.Where( sound => sound.Cue.Entity == cue.Entity && sound.Cue.Channel == cue.Channel ) )
			{
				sound.Handle.Stop();
			}
		}

		if ( Open( path ) is not { } handle )
			return;

		var playing = new Playing( cue, path, handle, handle.Volume, handle.Pitch );
		handle.Volume = playing.Volume * cue.Volume;
		handle.Pitch = playing.Pitch * cue.Pitch;
		handle.Position = cue.Origin;
		SetReach( handle, cue.Level );
		sounds.Add( playing );

		if ( cue.Entity == World.Client.PlayerIndex )
			Follow( handle, Scene.Camera.GameObject );
		else if ( World.FindIndex( cue.Entity ) is { } view && World.Client.Entities.Find( cue.Entity ).IsVisible )
			Follow( handle, view.GameObject );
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

	// sets how far a sound carries, where a level of 0 is heard everywhere
	private static void SetReach( SoundHandle handle, int level )
	{
		handle.ListenLocal = false;
		handle.DistanceAttenuation = level > 0;
		handle.SpacialBlend = level > 0 ? 1 : 0;

		if ( level <= 0 )
			return;

		handle.FalloffMode = SoundFalloffMode.Physical;
		handle.MinDistance = MathF.Min( MAX_DISTANCE, REFERENCE_DISTANCE * MathF.Pow( 10, (level - REFERENCE_LEVEL) / 20 ) );
		handle.Distance = MathF.Min( MAX_DISTANCE, handle.MinDistance / QUIETEST );
	}

	private static void Follow( SoundHandle handle, GameObject target )
	{
		handle.Parent = target;
		handle.LocalTransform = global::Transform.Zero;
		handle.FollowParent = true;
	}

	private void LogOnce( string text )
	{
		if ( logged.Add( text ) )
			Log.Info( text );
	}
}
