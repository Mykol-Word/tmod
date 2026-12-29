using System.ComponentModel;

namespace TerrysMod;

// an icon of windows with words next to it, lit under the mouse if it can be pressed
public sealed class IconRow : Control
{
	private const int ICON_WIDTH = 30;

	private static readonly Font icons = new( "Segoe MDL2 Assets", 12 );

	private readonly bool is_button;
	private string icon;
	private bool is_hovered;

	[DesignerSerializationVisibility( DesignerSerializationVisibility.Hidden )]
	public string Icon
	{
		get => icon;
		set
		{
			icon = value;
			Invalidate();
		}
	}

	[DesignerSerializationVisibility( DesignerSerializationVisibility.Hidden )]
	public Color IconColor { get; set; } = Theme.TEXT;

	public IconRow( string icon, string text, bool is_button )
	{
		this.icon = icon;
		this.is_button = is_button;
		Text = text;
		DoubleBuffered = true;
		Dock = DockStyle.Top;
		Height = 34;
		Cursor = is_button ? Cursors.Hand : Cursors.Default;
	}

	protected override void OnMouseEnter( EventArgs e )
	{
		is_hovered = is_button;
		Invalidate();
	}

	protected override void OnMouseLeave( EventArgs e )
	{
		is_hovered = false;
		Invalidate();
	}

	protected override void OnTextChanged( EventArgs e )
	{
		Invalidate();
	}

	protected override void OnPaint( PaintEventArgs e )
	{
		var width = LogicalToDeviceUnits( ICON_WIDTH );
		TextRenderer.DrawText( e.Graphics, icon, icons, new Rectangle( 0, 0, width, Height ), IconColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding );
		TextRenderer.DrawText( e.Graphics, Text, Font, new Rectangle( width, 0, Width - width, Height ), is_hovered ? Color.White : ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix );
	}
}
