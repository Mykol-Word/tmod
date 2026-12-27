// text a map or addon shows somewhere on the screen, where a place below zero is the middle
public sealed record HudText( int Channel, float X, float Y, uint Colour, float FadeIn, float FadeOut, float Hold, string Text )
{
	private const int CENTER_CHANNEL = -1;
	private const float CENTER_HEIGHT = 0.35f;
	private const float CENTER_SECONDS = 2;

	// returns a text where source prints what everyone should notice, which takes the place of the last
	public static HudText InCenter( string text )
	{
		return new HudText( CENTER_CHANNEL, -1, CENTER_HEIGHT, uint.MaxValue, 0, 0, CENTER_SECONDS, text );
	}
}
