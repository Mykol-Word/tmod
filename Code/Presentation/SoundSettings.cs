using Sandbox.Audio;

// makes everything as loud as the player's settings by gmod's names say, on top of s&box's own
public sealed class SoundSettings : GameObjectSystem<SoundSettings>
{
	public const string VOLUME = "volume";
	public const string EFFECTS = "volume_sfx";
	public const string MUSIC = "snd_musicvolume";
	public const string SPEECH = "voice_scale";
	public const string MUTES_BEHIND = "snd_mute_losefocus";

	private const string EFFECTS_MIXER = "Game";
	private const string MUSIC_MIXER = "Music";
	private const string SPEECH_MIXER = "Voice";

	// what stands before the names of sounds that are music
	private const char MUSIC_MARK = '#';

	public SoundSettings( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, Apply, "SoundSettings" );
	}

	// has a sound be as loud as music if its name says it is that
	public static void Route( SoundHandle sound, string name )
	{
		if ( name.Contains( MUSIC_MARK ) )
			sound.TargetMixer = Mixer.FindMixerByName( MUSIC_MIXER );
	}

	// has a sound be as loud as what players say
	public static void RouteSpeech( SoundHandle sound )
	{
		sound.TargetMixer = Mixer.FindMixerByName( SPEECH_MIXER );
	}

	private void Apply()
	{
		if ( Scene.IsEditor )
			return;

		var is_muted = !Application.IsFocused && PlayerSettings.IsOn( MUTES_BEHIND );
		Mixer.Master.Volume = is_muted ? 0 : PlayerSettings.GetNumber( VOLUME );
		SetVolume( EFFECTS_MIXER, EFFECTS );
		SetVolume( MUSIC_MIXER, MUSIC );
		SetVolume( SPEECH_MIXER, SPEECH );
	}

	private static void SetVolume( string mixer, string setting )
	{
		if ( Mixer.FindMixerByName( mixer ) is { } found )
			found.Volume = PlayerSettings.GetNumber( setting );
	}
}
