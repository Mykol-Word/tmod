using Microsoft.Win32;

namespace TerrysMod;

// whether windows opens the bridge when the player signs in
public static class Autostart
{
	private const string KEY = @"Software\Microsoft\Windows\CurrentVersion\Run";
	private const string NAME = "TerrysModBridge";

	// true if the bridge opens with windows
	public static bool IsOn
	{
		get
		{
			using var key = Registry.CurrentUser.OpenSubKey( KEY );
			return key?.GetValue( NAME ) is not null;
		}
	}

	// has windows open the bridge from where it is now, or no longer
	public static void Set( bool is_on )
	{
		using var key = Registry.CurrentUser.CreateSubKey( KEY );

		if ( is_on )
			key.SetValue( NAME, $"\"{Environment.ProcessPath}\"" );
		else
			key.DeleteValue( NAME, false );
	}
}
