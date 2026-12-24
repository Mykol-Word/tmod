using System;

// what a sound message does, as numbered by the source engine
[Flags]
public enum SoundFlags
{
	None = 0,
	ChangeVolume = 1,
	ChangePitch = 2,
	Stop = 4,
	StopLooping = 32,
	IgnoreName = 512
}
