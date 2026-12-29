using System.Runtime.InteropServices;

namespace TerrysMod;

// a dark bar in place of the one windows draws, which moves, minimizes and closes its window
public sealed class TitleBar : Panel
{
	private const int HEIGHT = 36;
	private const int BUTTON_WIDTH = 46;
	private const int LOGO = 16;
	private const int PRESSED_IN_BAR = 0xa1;
	private const int CAPTION = 2;
	private const string MINIMIZE_ICON = "\ue921";
	private const string CLOSE_ICON = "\ue8bb";

	public TitleBar( Form window )
	{
		Dock = DockStyle.Top;
		Height = HEIGHT;
		BackColor = Theme.BAR;

		var logo = new PictureBox { Image = new Icon( window.Icon, 32, 32 ).ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle( 12, (HEIGHT - LOGO) / 2, LOGO, LOGO ) };
		var title = new Label { Text = window.Text, Dock = DockStyle.Fill, Font = new Font( "Segoe UI", 9 ), ForeColor = Theme.TEXT, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding( 34, 0, 0, 0 ) };
		Controls.Add( logo );
		Controls.Add( title );
		Controls.Add( MakeButton( MINIMIZE_ICON, "Minimize", Theme.HOVER, () => window.WindowState = FormWindowState.Minimized ) );
		Controls.Add( MakeButton( CLOSE_ICON, "Close", Theme.CLOSE, window.Close ) );

		foreach ( var part in new Control[] { logo, title } )
		{
			part.MouseDown += ( _, _ ) =>
			{
				ReleaseCapture();
				SendMessageW( window.Handle, PRESSED_IN_BAR, CAPTION, 0 );
			};
		}
	}

	private static Button MakeButton( string icon, string name, Color hover, Action on_click )
	{
		var button = Theme.MakeButton( icon, Theme.BAR, hover, on_click );
		button.AccessibleName = name;
		button.Dock = DockStyle.Right;
		button.Width = BUTTON_WIDTH;
		button.Font = new Font( "Segoe MDL2 Assets", 7.5f );
		button.ForeColor = Theme.TEXT;
		button.TabStop = false;
		return button;
	}

	[DllImport( "user32" )]
	private static extern bool ReleaseCapture();

	[DllImport( "user32" )]
	private static extern IntPtr SendMessageW( IntPtr window, int message, IntPtr kind, IntPtr place );
}
