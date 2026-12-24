// how the server wants the player's view to shake
public readonly record struct ViewShake( ShakeCommand Command, float Amplitude, float Frequency, float Duration );

public enum ShakeCommand : byte
{
	Start,
	Stop,
	Amplitude,
	Frequency
}
