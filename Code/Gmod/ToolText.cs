// what the held tool is called and does
public sealed record ToolText( string Title, string Description )
{
	private const string TOOL_GUN = "gmod_tool";
	private const string TOOL_SETTING = "gmod_toolmode";

	// returns the text for the tool a player holds, or null if it is not a tool
	public static ToolText For( PlayerControl player )
	{
		if ( player?.Weapon is not { } weapon || player.Client.GetClassName( weapon ) != TOOL_GUN )
			return null;

		if ( !player.Client.UserInfo.TryGetValue( TOOL_SETTING, out var tool ) )
			return null;

		var description = FindPhrase( $"tool.hint.{tool}.description" ) ?? FindPhrase( $"tool.hint.{tool}tool.description" );
		return new ToolText( FindPhrase( $"tool.name.{tool}" ) ?? tool.Replace( '_', ' ' ).ToTitleCase(), description ?? "" );
	}

	// returns a phrase in the player's language, or null if there is none
	private static string FindPhrase( string token )
	{
		var phrase = Game.Language.GetPhrase( token );
		return phrase == token ? null : phrase;
	}
}
