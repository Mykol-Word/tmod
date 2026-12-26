using System;

// what the corners of the screen say about the player, where anything below zero is not shown
public readonly record struct HudReadout( bool ShowsVitals, int Health, int Armour, bool ShowsAmmo, int Clip, int Reserve, int Secondary );

// paints health, armour and ammo the way half-life 2 does, in its units of which the screen is 480 high
public sealed class HudNumbers : HudSection
{
	private const string DIGITS = "Roboto Condensed";
	private const string TITLES = "Inter";
	private const float SCREEN = 480;
	private const float TOP = 432;
	private const float HEIGHT = 36;
	private const float CORNER = 4;
	private const float WIDTH = 102;
	private const float LEFT = 16;
	private const float ARMOUR_LEFT = 140;
	private const float TITLE_INSET = 8;
	private const float TITLE_SIZE = 6.8f;
	private const float TITLE_BOTTOM = 26;
	private const float DIGIT_SIZE = 28;
	private const float DIGIT_STEP = 14.6f;
	private const float SMALL_SIZE = 14;
	private const float SMALL_STEP = 7.3f;
	private const float DIGIT_BOTTOM = 29;
	private const float VITALS_DIGITS = 50;

	// how far the boxes of ammo are from the right, which make room for a second kind
	private const float AMMO_RIGHT = 150;
	private const float AMMO_RIGHT_OF_TWO = 240;
	private const float AMMO_WIDTH = 136;
	private const float AMMO_DIGITS = 40;
	private const float RESERVE_DIGITS = 102;
	private const float SECOND_RIGHT = 97;
	private const float SECOND_WIDTH = 87;
	private const float SECOND_DIGITS = 26;

	private const int LOW_HEALTH = 20;

	// how high capitals and digits are in these fonts, as a part of their size
	private const float CAPITALS = 0.711f;

	private static readonly Color PLAIN = Color.FromBytes( 255, 220, 0, 220 );
	private static readonly Color BACK = Color.FromBytes( 0, 0, 0, 90 );
	private static readonly Color DAMAGED = Color.FromBytes( 255, 0, 0, 230 );
	private static readonly Color DAMAGED_BACK = Color.FromBytes( 180, 0, 0, 200 );

	public HudReadout Data { get; set; }

	private float Unit => Canvas.PixelSize.y / SCREEN;

	private Rect Corners => new( CanvasRect.Left, CanvasRect.Top + TOP * Unit, CanvasRect.Width, CanvasRect.Height - TOP * Unit );

	public override void GetCompositeRegions( List<Rect> regions )
	{
		if ( Data.ShowsVitals || Data.ShowsAmmo )
			regions.Add( Corners );
	}

	public override void Paint( Painter painter )
	{
		if ( !IsPainting( Corners ) )
			return;

		if ( Data.ShowsVitals )
			PaintVitals( painter );

		if ( Data.ShowsAmmo )
			PaintAmmo( painter );
	}

	private void PaintVitals( Painter painter )
	{
		var is_low = Data.Health < LOW_HEALTH;
		var pulse = 0.5f + 0.5f * MathF.Cos( RealTime.Now * MathF.PI * 2 );
		PaintBox( painter, LEFT, WIDTH, is_low ? Color.Lerp( BACK, DAMAGED_BACK, pulse ) : BACK );
		PaintTitle( painter, "HEALTH", LEFT, is_low ? DAMAGED : PLAIN );
		PaintDigits( painter, Data.Health, LEFT + VITALS_DIGITS, is_low ? DAMAGED : PLAIN );

		if ( Data.Armour <= 0 )
			return;

		PaintBox( painter, ARMOUR_LEFT, WIDTH, BACK );
		PaintTitle( painter, "SUIT", ARMOUR_LEFT, PLAIN );
		PaintDigits( painter, Data.Armour, ARMOUR_LEFT + VITALS_DIGITS, PLAIN );
	}

	private void PaintAmmo( Painter painter )
	{
		var right = Canvas.PixelSize.x / Unit;
		var has_second = Data.Secondary >= 0;
		var left = right - (has_second ? AMMO_RIGHT_OF_TWO : AMMO_RIGHT);
		var main = Data.Clip >= 0 ? Data.Clip : Data.Reserve;

		if ( main >= 0 )
		{
			var colour = main == 0 ? DAMAGED : PLAIN;
			PaintBox( painter, left, AMMO_WIDTH, BACK );
			PaintTitle( painter, "AMMO", left, colour );
			PaintDigits( painter, main, left + AMMO_DIGITS, colour );

			if ( Data.Clip >= 0 && Data.Reserve >= 0 )
				PaintDigits( painter, Data.Reserve, left + RESERVE_DIGITS, colour, true );
		}

		if ( !has_second )
			return;

		var second = right - SECOND_RIGHT;
		var second_colour = Data.Secondary == 0 ? DAMAGED : PLAIN;
		PaintBox( painter, second, SECOND_WIDTH, BACK );
		PaintTitle( painter, "ALT", second, second_colour );
		PaintDigits( painter, Data.Secondary, second + SECOND_DIGITS, second_colour );
	}

	private void PaintBox( Painter painter, float left, float width, Color colour )
	{
		painter.Fill = colour;
		painter.Rect( new Rect( left * Unit, TOP * Unit, width * Unit, HEIGHT * Unit ), CORNER * Unit );
	}

	private void PaintTitle( Painter painter, string text, float left, Color colour )
	{
		painter.TextStyle = new TextStyle( TITLES, TITLE_SIZE * Unit, colour ) { FontWeight = 700, Alignment = TextFlag.LeftCenter };
		painter.Text( text, GetLine( left + TITLE_INSET, WIDTH, TITLE_BOTTOM, TITLE_SIZE ) );
	}

	// paints each digit in a place of its own, which are all as wide
	private void PaintDigits( Painter painter, int number, float left, Color colour, bool is_small = false )
	{
		var size = is_small ? SMALL_SIZE : DIGIT_SIZE;
		var step = is_small ? SMALL_STEP : DIGIT_STEP;
		painter.TextStyle = new TextStyle( DIGITS, size * Unit, colour ) { FontWeight = is_small ? 700 : 400, Alignment = TextFlag.Center };

		foreach ( var digit in $"{Math.Max( number, 0 )}" )
		{
			painter.Text( $"{digit}", GetLine( left, step, DIGIT_BOTTOM, size ) );
			left += step;
		}
	}

	// returns a box whose middle is that of capitals that stand on a line below the top of the hud
	private Rect GetLine( float left, float width, float bottom, float size )
	{
		var middle = TOP + bottom - size * CAPITALS / 2;
		return new Rect( left * Unit, (middle - size) * Unit, width * Unit, size * 2 * Unit );
	}
}
