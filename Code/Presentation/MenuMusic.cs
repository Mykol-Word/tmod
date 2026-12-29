using Sandbox.Audio;

// plays a sound quietly for as long as the scene it is in is open, over and over if the sound's file says so
public sealed class MenuMusic : Component
{
	private const float FADE_SECONDS = 2f;
	private const float STOP_SECONDS = 0.5f;

	[Property] public SoundFile Music { get; set; }
	[Property, Range( 0, 1 )] public float Volume { get; set; } = 0.14f;

	private SoundHandle playing;

	protected override void OnEnabled()
	{
		playing = Sound.PlayFile( Music, Volume, fadeInTime: FADE_SECONDS );
		playing.TargetMixer = Mixer.FindMixerByName( SoundSettings.MUSIC_MIXER );
		playing.ListenLocal = true;
	}

	protected override void OnDisabled()
	{
		playing.Stop( STOP_SECONDS );
	}
}
