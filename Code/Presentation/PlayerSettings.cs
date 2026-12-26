// what the player chose for themselves on every server
public static class PlayerSettings
{
	// what gmod calls the field of view, which servers are told
	public const string FIELD_OF_VIEW = "fov_desired";
	public const float MIN_FIELD_OF_VIEW = 75;
	public const float MAX_FIELD_OF_VIEW = 100;

	// the horizontal field of view a 4:3 screen would have
	[ConVar( "gmod_fov", Sandbox.ConVarFlags.Saved, Min = MIN_FIELD_OF_VIEW, Max = MAX_FIELD_OF_VIEW )]
	public static float FieldOfView { get; set; } = MIN_FIELD_OF_VIEW;

	// true to show the page servers have for those who are joining
	[ConVar( "gmod_loading_pages", Sandbox.ConVarFlags.Saved )]
	public static bool ShowsLoadingPages { get; set; } = true;

	// true to show gmod's own models, pictures and sounds where there is an installed copy to take them from
	[ConVar( "gmod_use_installed", Sandbox.ConVarFlags.Saved )]
	public static bool UsesInstalledGmod { get; set; } = true;

	public static void SetInstalledGmod( bool uses )
	{
		UsesInstalledGmod = uses;
	}

	public static void SetLoadingPages( bool shows )
	{
		ShowsLoadingPages = shows;
	}

	// changes the field of view and tells the server
	public static void SetFieldOfView( float degrees )
	{
		FieldOfView = degrees;
		ServerSession.Client?.SetUserInfo( FIELD_OF_VIEW, $"{degrees}" );
	}
}
