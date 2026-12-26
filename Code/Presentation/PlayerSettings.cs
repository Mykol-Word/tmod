// what the player chose for themselves on every server
public static class PlayerSettings
{
	// what gmod calls the field of view, which servers are told
	public const string FIELD_OF_VIEW = "fov_desired";
	public const float MIN_FIELD_OF_VIEW = 75;
	public const float MAX_FIELD_OF_VIEW = 100;

	// where the settings of scripts are
	public const string FOLDER = "gmod/settings";
	public const string SHOWS_LOADING_PAGES = "cl_enable_loadingurl";
	public const string HEARS_VOICE = "voice_enable";
	public const string SWITCHES_FAST = "hud_fastswitch";
	public const string DOWNLOADS = "cl_downloadfilter";

	// the values gmod's own settings have until the player changes them
	private const string STANDARD = "lua/convars.txt";
	private static Dictionary<string, string> standard;
	private static SavedSettings saved;

	// the settings that are known by gmod's names, read once they are needed as the storage is not there yet when the game's code loads
	public static SavedSettings Saved => saved ??= new SavedSettings( new DiskFolder( FOLDER ) );

	// the horizontal field of view a 4:3 screen would have
	[ConVar( "gmod_fov", Sandbox.ConVarFlags.Saved, Min = MIN_FIELD_OF_VIEW, Max = MAX_FIELD_OF_VIEW )]
	public static float FieldOfView { get; set; } = MIN_FIELD_OF_VIEW;

	// true to show gmod's own models, pictures and sounds where there is an installed copy to take them from
	[ConVar( "gmod_use_installed", Sandbox.ConVarFlags.Saved )]
	public static bool UsesInstalledGmod { get; set; } = true;

	public static void SetInstalledGmod( bool uses )
	{
		UsesInstalledGmod = uses;
	}

	// returns one of gmod's settings as text
	public static string Get( string name )
	{
		standard ??= FileSystem.Mounted.ReadAllText( STANDARD ).Split( '\n', System.StringSplitOptions.TrimEntries | System.StringSplitOptions.RemoveEmptyEntries ).Select( line => line.TrimStart( '+', '*' ).Split( ' ', 2 ) ).ToDictionary( parts => parts[0], parts => parts.ElementAtOrDefault( 1 ) ?? "" );
		return Saved.Find( name ) ?? standard.GetValueOrDefault( name, "" );
	}

	// returns one of gmod's settings that is a share of 1
	public static float GetNumber( string name )
	{
		return Get( name ).ToFloat().Clamp( 0, 1 );
	}

	// returns true for those of gmod's settings that are on
	public static bool IsOn( string name )
	{
		return Get( name ).ToFloat() != 0;
	}

	// changes one of gmod's settings, for the scripts of the server too
	public static void Set( string name, string value )
	{
		if ( ServerSession.Lua?.Lua is { } lua )
			lua.TryRun( () => lua.ConVars.Set( lua.ConVars.Find( name ), value ) );
		else
			Saved.Set( name, value );
	}

	// changes the field of view and tells the server
	public static void SetFieldOfView( float degrees )
	{
		FieldOfView = degrees;
		ServerSession.Client?.SetUserInfo( FIELD_OF_VIEW, $"{degrees}" );
	}
}
