using System;

// the keys from f1 on, which s&box keeps from games, so alt and the row of numbers stand for them
public static class FunctionKeys
{
	public const int FIRST = 92;
	private const string HOLD = "alt";
	private const float TAP_SECONDS = 0.1f;

	private static readonly string[] ROW = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "="];

	private static int tapped;
	private static RealTimeSince since_tap;

	// true while the numbers do not stand for themselves
	public static bool IsHeld => Input.Keyboard.Down( HOLD );

	// returns true if the key with a number is down, counted from 1
	public static bool IsDown( int number )
	{
		return number == tapped && since_tap < TAP_SECONDS || IsHeld && Input.Keyboard.Down( ROW[number - 1] );
	}

	// returns true in the frame the key with a number went down on the keyboard
	public static bool IsPressed( int number )
	{
		return IsHeld && Input.Keyboard.Pressed( ROW[number - 1] );
	}

	// keeps the numbers from picking weapons while they do not stand for themselves
	public static void ReleaseNumbers()
	{
		if ( !IsHeld )
			return;

		foreach ( var key in ROW.Where( key => char.IsDigit( key[0] ) ) )
		{
			Input.ReleaseAction( $"Slot{key}" );
		}
	}

	// presses a key for a moment without the keyboard
	public static void Tap( int number )
	{
		tapped = number;
		since_tap = 0;
	}

	// returns which of the keys one of gmod's button numbers is, or null if it is another key
	public static int? Find( int button )
	{
		return button >= FIRST && button < FIRST + ROW.Length ? button - FIRST + 1 : null;
	}

	// returns true if a key is one of the row that stands for others
	public static bool Uses( string key )
	{
		return Array.IndexOf( ROW, key ) >= 0;
	}
}
