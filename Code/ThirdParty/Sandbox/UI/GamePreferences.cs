namespace Sandbox;

/// <summary>
/// The choices from sandbox mode's GamePreferences that its menu uses.
/// </summary>
internal static class GamePreferences
{
	[ConVar( "terry.ui_theme", ConVarFlags.Saved )]
	public static InterfaceTheme Theme { get; set; } = InterfaceTheme.Light;

	internal static void SetTheme( InterfaceTheme theme ) => ConsoleSystem.SetValue( "terry.ui_theme", theme.ToString() );
}
