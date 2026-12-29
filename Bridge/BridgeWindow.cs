using System.Runtime.InteropServices;

namespace TerrysMod;

// what players see of the bridge
public sealed class BridgeWindow : Form
{
	private const int WIDTH = 380;
	private const int SIDE = 20;
	private const int MINIMIZABLE = 0x20000;
	private const int SHADOW = 0x20000;
	private const int CORNERS = 33;
	private const int ROUND = 2;
	private const int BORDER = 34;

	private const string WAITING_ICON = "\ue895";
	private const string CONNECTED_ICON = "\ue73e";
	private const string ASKING_ICON = "\ue8d7";
	private const string OFF_ICON = "\ue739";
	private const string ON_ICON = "\ue73a";
	private const string CLOSED_ICON = "\ue76c";
	private const string OPEN_ICON = "\ue70d";
	private const string ANSWER = "s&box can't connect to Garry's Mod servers on its own. The bridge forwards the traffic between them and signs you in through Steam as playing Garry's Mod, since servers only accept Garry's Mod players.";

	private readonly IconRow status = new( WAITING_ICON, "", false ) { Font = new Font( "Segoe UI Semibold", 13 ), ForeColor = Color.White, Height = 40 };
	private readonly Label hint = new() { Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.FAINT, UseMnemonic = false, Padding = new Padding( 27, 0, 0, 12 ) };
	private readonly FlowLayoutPanel choices = new() { Dock = DockStyle.Top, AutoSize = true, Visible = false, Padding = new Padding( 0, 4, 0, 14 ) };
	private TaskCompletionSource<bool> asked;
	private int games;

	// gives a window without a frame its shadow, and lets the taskbar minimize it
	protected override CreateParams CreateParams
	{
		get
		{
			var window = base.CreateParams;
			window.Style |= MINIMIZABLE;
			window.ClassStyle |= SHADOW;
			return window;
		}
	}

	public BridgeWindow()
	{
		using var icon = typeof( BridgeWindow ).Assembly.GetManifestResourceStream( "bridge.ico" );
		Icon = new Icon( icon );
		Text = "Terry's Mod Bridge";
		Font = new Font( "Segoe UI", 10 );
		AutoScaleDimensions = new SizeF( 96, 96 );
		AutoScaleMode = AutoScaleMode.Dpi;
		FormBorderStyle = FormBorderStyle.None;
		Width = WIDTH;
		StartPosition = FormStartPosition.CenterScreen;
		BackColor = Theme.BACK;
		ForeColor = Theme.TEXT;

		var starts = new IconRow( Autostart.IsOn ? ON_ICON : OFF_ICON, "Start with Windows", true );

		starts.Click += ( _, _ ) =>
		{
			Autostart.Set( !Autostart.IsOn );
			starts.Icon = Autostart.IsOn ? ON_ICON : OFF_ICON;
		};

		var answer = new Label { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size( WIDTH - SIDE * 2, 0 ), Text = ANSWER, UseMnemonic = false, Visible = false, ForeColor = Theme.FAINT, Padding = new Padding( 27, 2, 0, 8 ) };
		var question = new IconRow( CLOSED_ICON, "What is the bridge?", true );

		question.Click += ( _, _ ) =>
		{
			answer.Visible = !answer.Visible;
			question.Icon = answer.Visible ? OPEN_ICON : CLOSED_ICON;
		};

		choices.Controls.Add( MakeChoice( "Allow", Theme.BRAND_FILL, Theme.BRAND, true ) );
		choices.Controls.Add( MakeChoice( "Don't allow", Theme.BUTTON, Theme.HOVER, false ) );

		var top = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding( SIDE, 14, SIDE, 4 ) };
		AddRows( top, status, hint, choices );
		var bottom = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding( SIDE, 8, SIDE, 10 ) };
		AddRows( bottom, starts, question, answer );
		AddRows( this, new TitleBar( this ), top, new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.LINE }, bottom );
		bottom.SizeChanged += ( _, _ ) => Height = bottom.Bottom;
		bottom.LocationChanged += ( _, _ ) => Height = bottom.Bottom;
		ShowState();

		// the game may connect as soon as there is a handle
		_ = Handle;
	}

	// notes that a game has connected or, with a -1, that one has left
	public void CountGame( int change )
	{
		BeginInvoke( () =>
		{
			games += change;
			ShowState();
		} );
	}

	// returns true if the player lets a new game use the bridge, and false right away while they are being asked already
	public async Task<bool> AskPlayer()
	{
		return await InvokeAsync( async _ =>
		{
			if ( asked is not null )
				return false;

			asked = new TaskCompletionSource<bool>( TaskCreationOptions.RunContinuationsAsynchronously );
			ShowState();
			WindowState = FormWindowState.Normal;
			TopMost = true;
			Activate();
			return await asked.Task;
		}, CancellationToken.None );
	}

	protected override void OnHandleCreated( EventArgs e )
	{
		base.OnHandleCreated( e );
		var round = ROUND;
		var line = ColorTranslator.ToWin32( Theme.LINE );
		DwmSetWindowAttribute( Handle, CORNERS, ref round, sizeof( int ) );
		DwmSetWindowAttribute( Handle, BORDER, ref line, sizeof( int ) );
	}

	private Button MakeChoice( string text, Color colour, Color hover, bool is_allowed )
	{
		var button = Theme.MakeButton( text, colour, hover, () => Answer( is_allowed ) );
		button.Size = new Size( 120, 34 );
		button.Margin = new Padding( 0, 0, 8, 0 );
		return button;
	}

	private void Answer( bool is_allowed )
	{
		var waiting = asked;
		asked = null;
		TopMost = false;
		ShowState();
		waiting.SetResult( is_allowed );
	}

	private void ShowState()
	{
		var is_asking = asked is not null;
		status.Icon = is_asking ? ASKING_ICON : games > 0 ? CONNECTED_ICON : WAITING_ICON;
		status.IconColor = is_asking || games > 0 ? Theme.BRAND : Theme.FAINT;
		status.Text = is_asking ? "Allow Terry's Mod to connect?" : games > 0 ? "Connected" : "Waiting for the game";
		hint.Text = games > 0 ? "Keep this open while you play" : "Open Terry's Mod in s&box";
		hint.Visible = !is_asking;
		choices.Visible = is_asking;
	}

	// puts controls below each other, which windows does from the last to the first
	private static void AddRows( Control parent, params Control[] rows )
	{
		parent.Controls.AddRange( rows.Reverse().ToArray() );
	}

	[DllImport( "dwmapi" )]
	private static extern int DwmSetWindowAttribute( IntPtr window, int attribute, ref int value, int size );
}
