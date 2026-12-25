using Sandbox.Audio;

// muffles everything the player hears, by gmod's numbers for ways to do so
public sealed class Hearing : Component
{
	private const float MUFFLED = 700;
	private const float SHOCK_TIME = 4;

	private static readonly HashSet<int> LASTING = [14, 15, 16, 30, 31];

	// what an explosion close by does, which wears off by itself
	private static readonly HashSet<int> SHOCKS = [32, 33, 34, 35, 36, 37];

	private readonly LowPassProcessor muffle = new() { Frequency = MUFFLED };
	private TimeUntil end;

	// changes to one of the ways to hear, where those that are not about muffling sound as usual
	public void Set( int preset )
	{
		Enabled = LASTING.Contains( preset ) || SHOCKS.Contains( preset );
		end = SHOCKS.Contains( preset ) ? SHOCK_TIME : float.PositiveInfinity;
	}

	protected override void OnEnabled()
	{
		Mixer.Master.AddProcessor( muffle );
	}

	protected override void OnDisabled()
	{
		Mixer.Master.RemoveProcessor( muffle );
	}

	protected override void OnUpdate()
	{
		muffle.Mix = MathX.Clamp( end, 0, 1 );

		if ( end )
			Enabled = false;
	}
}
