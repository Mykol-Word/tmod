using System;
using Vector = System.Numerics.Vector3;

// a file or radio station from the internet that lua plays
public sealed class StreamedSound : IGameSound
{
	private readonly MusicPlayer player;
	private bool is_over;
	private bool is_deleted;

	public StreamedSound( string address, bool has_place )
	{
		player = MusicPlayer.PlayUrl( address );
		player.ListenLocal = !has_place;
		player.OnFinished = () => is_over = !IsLooping;
	}

	public bool IsPlaying => !is_over;
	public double Length => player.Duration;
	public float Level => Math.Clamp( player.Amplitude, 0, 1 );
	public IReadOnlyList<float> Spectrum => player.Spectrum.ToArray();

	// streams only play as they are
	public float Pitch { get; set; } = 1;

	public bool IsPaused
	{
		get => player.Paused;
		set => player.Paused = value;
	}

	public bool IsLooping
	{
		get => player.Repeat;
		set => player.Repeat = value;
	}

	public float Volume
	{
		get => player.Volume;
		set => player.Volume = value;
	}

	public Vector Position
	{
		get => player.Position;
		set => player.Position = value;
	}

	public double Time
	{
		get => player.PlaybackTime;
		set => player.Seek( (float)value );
	}

	public void Stop()
	{
		is_over = true;

		if ( is_deleted )
			return;

		is_deleted = true;
		player.Stop();
		player.Dispose();
	}
}
