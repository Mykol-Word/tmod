using Sandbox.UI;

// the settings of what the tool gun does
[Title( "#spawnmenu.tab.tools" ), Order( -100 ), Icon( "build" )]
public sealed class ToolsTab : SettingsTab, IUtilityTab
{
	protected override bool Holds( string tab ) => tab == ControlPanels.TOOLS;
	protected override bool HasShortcuts => true;
}

// the settings of everything else, with whatever addons have
[Title( "Utilities" ), Order( 0 ), Icon( "tune" )]
public sealed class UtilitiesTab : SettingsTab, IUtilityTab
{
	protected override bool Holds( string tab ) => tab is not (ControlPanels.TOOLS or ControlPanels.EFFECTS);
}

// the settings of what changes the picture of the world
[Title( "Effects" ), Order( 100 ), Icon( "auto_awesome" )]
public sealed class EffectsTab : SettingsTab, IUtilityTab
{
	protected override bool Holds( string tab ) => tab == ControlPanels.EFFECTS;
}
