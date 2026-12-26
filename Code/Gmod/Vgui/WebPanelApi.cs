using System;
using System.Net;
using System.Text.RegularExpressions;

// what gmod's panels that show web pages can do, as far as the platform lets games open those
public static class WebPanelApi
{
	private const int MAX_PAGE = 1024 * 1024;
	private const int MAX_TEXT = 16384;

	private static readonly Regex unseen = new( "<(script|style|head)\\b.*?</\\1>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline );
	private static readonly Regex breaks = new( "<(br|/p|/div|/li|/h[1-6]|/tr)\\b[^>]*>", RegexOptions.IgnoreCase );
	private static readonly Regex tags = new( "<[^>]*>" );
	private static readonly Regex spaces = new( "\\s+" );

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		void Set( string name, Action<LuaPanel, WebView, LuaCall> change )
		{
			api.Add( $"Panel:{name}", call =>
			{
				var panel = call.Object<LuaPanel>( 1, "Panel" );

				if ( panel.Web is { } web )
					change( panel, web, call );

				return call.Return();
			} );
		}

		foreach ( var name in new[] { "OpenURL", "SetURL" } )
		{
			Set( name, ( panel, web, call ) =>
			{
				panel.Rich.Clear();
				web.Open( call.String( 2 ) );
			} );
		}

		Set( "Refresh", ( _, web, _ ) => web.Move( 0 ) );
		Set( "GoBack", ( _, web, _ ) => web.Move( -1 ) );
		Set( "GoForward", ( _, web, _ ) => web.Move( 1 ) );
		Set( "GoToHistoryOffset", ( _, web, call ) => web.Move( call.Integer( 2 ) ) );
		Set( "StopLoading", ( _, _, _ ) => { } );
		Set( "UpdateHTMLTexture", ( _, web, _ ) => web.Update() );
		api.Add( "Panel:IsLoading", call => call.Return( call.Object<LuaPanel>( 1, "Panel" ).Web?.IsLoading ?? false ) );
		api.Add( "Panel:GetHTMLMaterial", call => call.Return( call.Object<LuaPanel>( 1, "Panel" ).Web?.Page?.Picture ) );

		// the platform keeps games from making pages of their own, so only their text can be shown
		Set( "SetHTML", ( panel, web, call ) =>
		{
			api.ReportMissing( "pages made of a script's own html, whose text is shown instead" );
			web.Close();
			panel.Rich.Clear();
			panel.Rich.Append( ReadText( call.String( 2 ) ) );
			panel.Rich.ScrollToStart();
		} );

		// and from running scripts in pages
		foreach ( var name in new[] { "RunJavascript", "Exec", "NewObject", "NewObjectCallback" } )
		{
			Set( name, ( _, _, _ ) => api.ReportMissing( "scripts in web pages" ) );
		}
	}

	// returns the text someone would read on a page
	public static string ReadText( string html )
	{
		var text = unseen.Replace( html.Length > MAX_PAGE ? html[..MAX_PAGE] : html, "" );
		text = breaks.Replace( spaces.Replace( text, " " ), "\n" );
		text = LuaText.ToBytes( WebUtility.HtmlDecode( LuaText.FromBytes( tags.Replace( text, "" ) ) ) );
		text = string.Join( '\n', text.Split( '\n' ).Select( line => line.Trim() ) ).Trim();
		return text.Length > MAX_TEXT ? text[..MAX_TEXT] : text;
	}
}
