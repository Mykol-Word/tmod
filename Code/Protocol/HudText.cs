// text a map or addon shows somewhere on the screen, where a place below zero is the middle
public sealed record HudText( int Channel, float X, float Y, uint Colour, float FadeIn, float FadeOut, float Hold, string Text );
