using System;

// the distances where something starts to fade and where it is gone
public readonly record struct FadeRange( float Start, float End )
{
	// returns 1 for what is fully seen from some distance, down to 0 for what is gone
	public float GetStrength( float distance )
	{
		if ( distance >= End )
			return 0;

		return distance <= Start ? 1 : Math.Clamp( (End - distance) / (End - Start), 0, 1 );
	}
}
