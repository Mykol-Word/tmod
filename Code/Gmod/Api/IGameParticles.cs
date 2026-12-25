using Vector = System.Numerics.Vector3;

// fire, smoke or the like that goes on until it is stopped
public interface IGameParticles
{
	// false once nothing of it is left to see
	bool IsRunning { get; }
	bool IsHidden { get; set; }

	// true while no time passes for it
	bool IsPaused { get; set; }

	void Place( Vector position, Vector angles, float scale );
	void Paint( Paint colour );

	// gives one of the other places it reaches to, by its number from 1
	void SetPoint( int number, Vector position, Vector angles, (Vector Mins, Vector Maxs) bounds = default );

	// makes no more of it, and takes away what there is if that should happen at once
	void Stop( bool at_once );
}
