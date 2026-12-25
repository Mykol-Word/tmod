using System;

// a web page of the engine's browser on one of gmod's panels
public sealed class WebPage : IWebPage
{
	private const int WHEEL_STEP = 40;
	private const uint ENTER = 13;

	private readonly WebSurface surface;
	private readonly LuaTexture image;
	private Texture texture;
	private string opened;

	public string Address => IsLoading ? opened : surface.Url ?? opened;
	public string Title => surface.PageTitle;
	public bool IsLoading { get; private set; }
	public LuaMaterial Picture { get; }

	public WebPage( ClientLua lua )
	{
		surface = Game.CreateWebSurface();
		surface.OnTexture = ShowPicture;
		image = new LuaTexture { Name = "web page", Meta = lua.Api.GetClass( "ITexture" ) };
		Picture = new LuaMaterial { Name = "web page", Meta = lua.Api.GetClass( "IMaterial" ) };
		Picture.Values["$basetexture"] = image;
	}

	public void Open( string address )
	{
		opened = address;
		IsLoading = true;
		surface.Url = address;
	}

	public void Resize( int width, int height )
	{
		if ( surface.Size != new Vector2( width, height ) )
			surface.Size = new Vector2( width, height );
	}

	public void MoveMouse( float x, float y )
	{
		surface.TellMouseMove( new Vector2( x, y ) );
	}

	public void PressMouse( int button, bool is_down )
	{
		surface.TellMouseButton( button switch { 1 => MouseButtons.Right, 2 => MouseButtons.Middle, _ => MouseButtons.Left }, is_down );
	}

	public void TurnWheel( int turn )
	{
		surface.TellMouseWheel( turn * WHEEL_STEP );
	}

	public void Focus( bool has_focus )
	{
		surface.HasKeyFocus = has_focus;
	}

	public void PressKey( uint key, KeyboardModifiers modifiers, bool is_down )
	{
		surface.TellKey( key, modifiers, is_down );

		// forms are sent by the letter of the key, which is not typed like others
		if ( key == ENTER && is_down )
			surface.TellChar( ENTER, modifiers );
	}

	public void Type( char letter )
	{
		if ( !char.IsControl( letter ) )
			surface.TellChar( letter, KeyboardModifiers.None );
	}

	public void Close()
	{
		surface.Dispose();
		texture?.Dispose();
		image.Shown = null;
	}

	// takes in how the page looks now
	private void ShowPicture( ReadOnlySpan<byte> pixels, Vector2 size )
	{
		if ( size.x < 1 || size.y < 1 )
			return;

		if ( texture is null || texture.Size != size )
		{
			texture?.Dispose();
			texture = Texture.Create( (int)size.x, (int)size.y, ImageFormat.BGRA8888 ).WithName( "web page" ).Finish();
			image.Shown = texture;
		}

		texture.Update( pixels, 0, 0, (int)size.x, (int)size.y );
		IsLoading = false;
	}
}
