using System;

// a page of the internet that is shown on a panel
public interface IWebPage
{
	// where the page is now, which follows the links pressed on it
	string Address { get; }
	string Title { get; }
	bool IsLoading { get; }

	// what the page looks like, for drawing it
	LuaMaterial Picture { get; }

	void Open( string address );
	void Resize( int width, int height );
	void MoveMouse( float x, float y );
	void PressMouse( int button, bool is_down );
	void TurnWheel( int turn );
	void Focus( bool has_focus );
	void Close();
}

// a panel's page, with what scripts are told about it and where it was before
public sealed class WebView
{
	private readonly ClientLua lua;
	private readonly LuaPanel panel;
	private readonly List<string> visited = new();
	private IWebPage page;
	private int current = -1;
	private bool was_loading;
	private string address = "";
	private string title = "";

	public IWebPage Page => page;
	public bool IsLoading => page?.IsLoading ?? false;

	public WebView( ClientLua lua, LuaPanel panel )
	{
		this.lua = lua;
		this.panel = panel;
	}

	// goes to an address, of which only those of the internet can be opened
	public void Open( string address )
	{
		if ( !address.Contains( "://" ) )
			address = $"https://{address}";

		if ( !Uri.TryCreate( address, UriKind.Absolute, out var uri ) || uri.Scheme is not ("http" or "https") )
		{
			lua.Api.ReportMissing( $"web pages at {address.Split( ':' )[0]} addresses" );
			return;
		}

		visited.RemoveRange( current + 1, visited.Count - current - 1 );
		visited.Add( uri.AbsoluteUri );
		current = visited.Count - 1;
		Show();
	}

	// goes back or on by a number of the addresses opened before
	public void Move( int steps )
	{
		if ( visited.Count == 0 )
			return;

		current = Math.Clamp( current + steps, 0, visited.Count - 1 );
		Show();
	}

	// keeps the page as large as its panel, and tells scripts where it is and when it is there
	public void Update()
	{
		if ( page is null )
			return;

		page.Resize( (int)Math.Max( panel.Width, 1 ), (int)Math.Max( panel.Height, 1 ) );

		if ( page.IsLoading && !was_loading )
			Tell( "OnBeginLoadingDocument" );

		if ( (page.Address ?? "") != address )
			Follow( page.Address ?? "", page.IsLoading || was_loading );

		if ( (page.Title ?? "") != title )
		{
			title = page.Title ?? "";
			Tell( "OnChangeTitle", title );
		}

		if ( was_loading && !page.IsLoading )
			TellReady();

		was_loading = page.IsLoading;
	}

	// notes that the page went somewhere, either sent on from what was opened or by a link pressed on it
	private void Follow( string next, bool is_opened )
	{
		address = next;

		if ( is_opened )
		{
			visited[current] = address;
		}
		else
		{
			visited.RemoveRange( current + 1, visited.Count - current - 1 );
			visited.Add( address );
			current++;
			Tell( "OnBeginLoadingDocument" );
			TellReady();
		}

		Tell( "OnChangeAddressBar" );
	}

	private void TellReady()
	{
		Tell( "OnDocumentReady" );
		Tell( "OnFinishLoadingDocument" );
	}

	private void Tell( string method, string text = null )
	{
		lua.Panels.CallMethod( panel, method, LuaText.ToBytes( text ?? page?.Address ?? "" ) );
	}

	public void Close()
	{
		page?.Close();
		page = null;
		was_loading = false;
	}

	private void Show()
	{
		page ??= lua.Screen.OpenPage();
		address = visited[current];
		page?.Open( address );
	}
}
