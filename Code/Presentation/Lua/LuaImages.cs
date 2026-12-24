using System;

// turns the images lua draws with into textures: the server's, those lua wrote, and the game's own
public sealed class LuaImages
{
	private const string OWN = "ui/gmod/";
	private const string ICONS = "icon16/";
	private const string AVATAR = "avatar:";
	private const int AVATAR_SIZE = 184;
	private const int ICON_SIZE = 16;
	private const int ICON_COLUMNS = 32;

	private readonly Dictionary<LuaTexture, Bitmap> bitmaps = new();
	private readonly Lazy<List<string>> icon_names = new( () => FileSystem.Mounted.ReadAllText( "lua/icons.txt" ).Split( '\n', StringSplitOptions.TrimEntries ).ToList() );
	private readonly Lazy<Bitmap> icons = new( () => ReadOwn( "icon16" ) );
	private readonly HashSet<string> logged = new();

	// what lua draws for, set once it exists
	public ClientLua Lua { get; set; }
	public ServerContent Content { get; set; }

	// returns the size of an image the game itself has under a gmod path, or null if it has none
	public (int Width, int Height)? FindSize( string path )
	{
		if ( path.StartsWith( AVATAR ) )
			return (AVATAR_SIZE, AVATAR_SIZE);

		var name = Trim( path );

		if ( name.StartsWith( ICONS ) )
			return icon_names.Value.Contains( name[ICONS.Length..] ) ? (ICON_SIZE, ICON_SIZE) : null;

		if ( !FileSystem.Mounted.FileExists( $"{OWN}{name}.png" ) )
			return null;

		using var image = ReadOwn( name );
		return (image.Width, image.Height);
	}

	// returns what to show for an image, or null if that is nothing
	public Texture Find( LuaTexture image )
	{
		if ( image is null || image.IsMissing )
			return null;

		if ( image.Shown is null && Load( image ) is { } texture )
			image.Shown = texture;

		return image.Shown as Texture;
	}

	// returns the colour of an image at a pixel
	public Color32 GetPixel( LuaTexture image, int x, int y )
	{
		if ( !bitmaps.TryGetValue( image, out var bitmap ) )
			bitmaps[image] = bitmap = Read( image ) ?? Find( image )?.GetBitmap( 0 );

		return bitmap is not null && x < bitmap.Width && y < bitmap.Height ? bitmap.GetPixel( x, y ).ToColor32() : default;
	}

	private Texture Load( LuaTexture image )
	{
		if ( image.IsTarget )
			return Texture.CreateRenderTarget().WithSize( image.Width, image.Height ).WithFormat( ImageFormat.RGBA8888 ).Create();

		if ( image.Name.StartsWith( AVATAR ) )
			return long.TryParse( Trim( image.Name )[AVATAR.Length..], out var id ) ? Texture.LoadAvatar( id, AVATAR_SIZE ) : null;

		if ( Content?.Materials.FindTexture( image.Name ) is { } texture )
			return texture;

		using var bitmap = Read( image );
		return bitmap?.ToTexture();
	}

	// returns the pixels of an image that is not one of gmod's textures, or null
	private Bitmap Read( LuaTexture image )
	{
		var name = Trim( image.Name );

		try
		{
			if ( name != image.Name && Lua.Materials.ReadImage( image.Name ) is { } contents )
				return Bitmap.CreateFromBytes( contents );
		}
		catch ( Exception error )
		{
			if ( logged.Add( image.Name ) )
				Log.Warning( $"could not read {image.Name}: {error.Message}" );

			return null;
		}

		if ( name.StartsWith( ICONS ) && icon_names.Value.IndexOf( name[ICONS.Length..] ) is >= 0 and var index )
			return icons.Value.Crop( new Rect( index % ICON_COLUMNS * ICON_SIZE, index / ICON_COLUMNS * ICON_SIZE, ICON_SIZE, ICON_SIZE ) );

		return FileSystem.Mounted.FileExists( $"{OWN}{name}.png" ) ? ReadOwn( name ) : null;
	}

	private static Bitmap ReadOwn( string name )
	{
		return Bitmap.CreateFromBytes( FileSystem.Mounted.ReadAllBytes( $"{OWN}{name}.png" ).ToArray() );
	}

	// returns a path without what kind of image it is
	private static string Trim( string path )
	{
		var end = path.LastIndexOf( '.' );
		return end > path.LastIndexOf( '/' ) ? path[..end] : path;
	}
}
