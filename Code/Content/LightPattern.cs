using System;

// how bright lamps of a style are over time, as letters where a is off, m is as bright as they were built and z is twice that
public static class LightPattern
{
	public const int STYLES = 64;

	private const int LETTERS_PER_SECOND = 10;
	private const float NORMAL = 'm' - 'a';

	// returns how many letters have passed at a time in seconds
	public static long GetLetter( double time )
	{
		return (long)(time * LETTERS_PER_SECOND);
	}

	// returns the brightness after some letters have passed, which is normal without a pattern
	public static float GetBrightness( string pattern, long letter )
	{
		if ( pattern.Length == 0 )
			return 1;

		return Math.Clamp( pattern[(int)(letter % pattern.Length)] - 'a', 0, 'z' - 'a' ) / NORMAL;
	}
}
