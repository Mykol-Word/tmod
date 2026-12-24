using System;

// a colour the server covers the screen with, or clears it of
public readonly record struct ScreenFade( float Duration, float Hold, FadeFlags Flags, uint Colour );

[Flags]
public enum FadeFlags : ushort
{
	In = 1,
	Out = 2,
	StayOut = 8,
	Purge = 16
}
