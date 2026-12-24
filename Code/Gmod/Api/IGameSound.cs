using Vector = System.Numerics.Vector3;

// a sound that is playing or can be played on
public interface IGameSound
{
	// false once it has ended or was stopped
	bool IsPlaying { get; }
	bool IsPaused { get; set; }
	bool IsLooping { get; set; }

	// 1 is as loud and as high as the file
	float Volume { get; set; }
	float Pitch { get; set; }

	// where it is heard from, for those that are somewhere
	Vector Position { get; set; }

	// how far it has played and how much there is, in seconds
	double Time { get; set; }
	double Length { get; }

	// how loud it is right now, from 0 to 1, and how much of each pitch there is in it
	float Level { get; }
	IReadOnlyList<float> Spectrum { get; }

	void Stop();
}
