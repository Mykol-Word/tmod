using Sandbox.UI;

namespace Sandbox;

partial class Feed : PanelComponent
{
	[Property] public Texture DeathIcon { get; set; }
	[Property] public Texture SuicideIcon { get; set; }
	[Property] public Texture NpcIcon { get; set; }

	/// <summary>
	/// Space between the notices and the kill feed below them
	/// </summary>
	const float NoticesGap = 8;

	protected override void OnEnabled()
	{
		base.OnEnabled();
		ServerSession.OnDeath += NotifyKill;
	}

	protected override void OnDisabled()
	{
		base.OnDisabled();
		ServerSession.OnDeath -= NotifyKill;
	}

	protected override void OnUpdate()
	{
		SetClass( "hide", !Hud.IsVisible( HudElement.KillFeed ) );

		// notices are rarer than kills, so they go on top and push the feed down while they're up
		var notices = Notices.Height;
		var top = notices > 0 ? Hud.Margin + notices + NoticesGap * Hud.Scale : Hud.Margin;

		Panel.Style.Top = Length.Pixels( top * Panel.ScaleFromScreen );
		Panel.Style.Right = Hud.MarginLength;
	}

	/// <summary>
	/// Adds a row for one death.
	/// </summary>
	public void NotifyKill( DeathNotice death )
	{
		var weaponIcon = Texture.Load( StandIn.ForWeapon( death.Inflictor )?.IconPath ?? "", false );
		bool isSuicide = string.IsNullOrEmpty( death.Attacker );

		Panel panel = new Panel();
		panel.AddClass( "entry" );

		if ( !isSuicide )
		{
			if ( death.IsAttackerNpc ) AddIcon( panel, NpcIcon )?.AddClass( "npc-icon" );
			var left = panel.AddChild<Label>( "name attacker" );
			left.Text = death.Attacker;
			left.Tokenize = false;
			left.SetClass( "npc", death.IsAttackerNpc );
		}
		else
		{
			panel.AddClass( "no-attacker" );
		}

		Panel icons = panel.AddChild<Panel>( "icons" );
		if ( weaponIcon.IsValid() )
		{
			AddIcon( icons, weaponIcon );
		}
		else
		{
			AddIcon( icons, isSuicide ? SuicideIcon : DeathIcon );
		}

		if ( death.IsVictimNpc ) AddIcon( panel, NpcIcon )?.AddClass( "npc-icon" );
		var right = panel.AddChild<Label>( "name victim" );
		right.Text = death.Victim;
		right.Tokenize = false;
		right.SetClass( "npc", death.IsVictimNpc );

		if ( death.IsMine )
			panel.AddClass( "is-me" );

		Panel?.AddChild( panel );
		Invoke( 7, () => panel.Delete() );
	}

	private Panel AddIcon( in Panel panel, Texture icon )
	{
		if ( !icon.IsValid() )
		{
			Log.Warning( "Couldn't create kill feed icon" );
			return null;
		}

		if ( icon.Width < 1 || icon.Height < 1 )
		{
			Log.Warning( "Tried to add an icon that is zero-sized" );
			return null;
		}

		var iconPanel = panel.AddChild<Panel>( "icon" );
		iconPanel.Style.SetBackgroundImage( icon );
		iconPanel.Style.AspectRatio = icon.Width / icon.Height;

		return iconPanel;
	}
}
