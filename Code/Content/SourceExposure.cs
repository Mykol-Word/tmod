using System;

// how bright source shows a scene, from how many points of the picture have each brightness
public static class SourceExposure
{
	// the brightnesses told apart, in even steps of their logarithm
	public const int STEPS = 128;
	public const float DARKEST = -10;
	public const float STEPS_PER_DOUBLING = 8;

	// few points may be brighter than the wanted brightness, and it stays as it is while they are near
	private const float BRIGHT_SHARE = 0.02f;
	private const float WANTED = 0.6f;
	private const float NEAR_LEAST = 0.57f;
	private const float NEAR_MOST = 0.65f;

	// half of the points may not be darker than this
	private const float LEAST_MEDIAN = 0.03f;

	private const float RATE_UP = 1;
	private const float RATE_DOWN = 3;

	// returns what to multiply light with in the end, given what it is multiplied with now
	public static float FindTarget( ReadOnlySpan<uint> counts, float current, float least, float most )
	{
		var bright = FindBrightness( counts, BRIGHT_SHARE );

		if ( bright <= 0 )
			return Math.Clamp( current, least, most );

		var is_near = bright * current is >= NEAR_LEAST and <= NEAR_MOST;
		var target = MathF.Max( is_near ? current : WANTED / bright, LEAST_MEDIAN / FindBrightness( counts, 0.5f ) );
		return Math.Clamp( target, least, most );
	}

	// returns the next step towards a target, which is quicker when it gets darker
	public static float Approach( float current, float target, float seconds )
	{
		var share = 1 - MathF.Exp( -seconds * (target < current ? RATE_DOWN : RATE_UP) );
		return current * MathF.Pow( target / current, share );
	}

	// returns the brightness a share of the points is above, or 0 if there are none
	public static float FindBrightness( ReadOnlySpan<uint> counts, float share )
	{
		var total = 0L;

		foreach ( var count in counts )
		{
			total += count;
		}

		var left = total * share;

		for ( var i = counts.Length - 1; i >= 0; i-- )
		{
			if ( counts[i] > 0 && counts[i] >= left )
				return MathF.Pow( 2, DARKEST + (i + 1 - left / counts[i]) / STEPS_PER_DOUBLING );

			left -= counts[i];
		}

		return 0;
	}
}
