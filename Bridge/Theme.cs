namespace TerrysMod;

// the colours of the bridge's window
public static class Theme
{
	public static readonly Color BACK = Color.FromArgb( 31, 31, 31 );
	public static readonly Color BAR = Color.FromArgb( 24, 24, 24 );
	public static readonly Color LINE = Color.FromArgb( 43, 43, 43 );
	public static readonly Color BUTTON = Color.FromArgb( 49, 49, 49 );
	public static readonly Color HOVER = Color.FromArgb( 60, 60, 60 );
	public static readonly Color CLOSE = Color.FromArgb( 196, 43, 28 );
	public static readonly Color TEXT = Color.FromArgb( 204, 204, 204 );
	public static readonly Color FAINT = Color.FromArgb( 157, 157, 157 );
	public static readonly Color BRAND = Color.FromArgb( 47, 191, 91 );
	public static readonly Color BRAND_FILL = Color.FromArgb( 35, 150, 74 );

	// returns a button without borders
	public static Button MakeButton( string text, Color colour, Color hover, Action on_click )
	{
		var button = new Button { Text = text, BackColor = colour, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, UseMnemonic = false };
		button.FlatAppearance.BorderSize = 0;
		button.FlatAppearance.MouseOverBackColor = hover;
		button.FlatAppearance.MouseDownBackColor = hover;
		button.Click += ( _, _ ) => on_click();
		return button;
	}
}
