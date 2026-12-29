using System;

// turns the images lua draws with into textures: the server's, those lua wrote, and the game's own
public sealed class LuaImages
{
	private const string OWN = "ui/gmod/";
	private const string SHAPE_SHADER = "shaders/lua_shape.shader";
	private const string CARD_SHADER = "shaders/sprite_card.shader";
	private const string LENS_SHADER = "shaders/sprite_lens.shader";
	private const float SOFT_DISTANCE = 8;
	private const string FRONT_SHAPE_SHADER = "shaders/lua_shape_front.shader";
	private const string ICONS = "icon16/";
	private const string THINGS = "entities/";
	private const string OLD_FOLDER = "vgui/";
	private const string AVATAR = "avatar:";
	private const int AVATAR_SIZE = 184;
	private const int ICON_SIZE = 16;
	private const int ICON_COLUMNS = 32;

	private readonly Dictionary<(Material, Texture), Material> repainted = new();
	private readonly Dictionary<LuaTexture, Bitmap> bitmaps = new();
	private readonly Lazy<List<string>> icon_names = new( () => FileSystem.Mounted.ReadAllText( "lua/icons.txt" ).Split( '\n', StringSplitOptions.TrimEntries ).ToList() );
	private readonly Lazy<Bitmap> icons = new( () => ReadOwn( "icon16" ) );
	private readonly HashSet<string> logged = new();
	private readonly Dictionary<(Texture, bool), Material> shapes = new();
	private readonly Dictionary<(Texture, bool), RenderAttributes> front_shapes = new();
	private Material front_material;

	// what lua draws for, set once it exists
	public ClientLua Lua { get; set; }
	public ServerContent Content { get; set; }

	// what takes pictures of models
	public ModelPictures Pictures { get; set; }

	// the server's entities as they are shown, once there are any
	public WorldView World { get; set; }

	// the models lua shows only a part of
	public ModelCut Cuts { get; } = new();

	// returns the size of an image the game itself has under a gmod path, or null if it has none
	public (int Width, int Height)? FindSize( string path )
	{
		if ( path.StartsWith( AVATAR ) )
			return (AVATAR_SIZE, AVATAR_SIZE);

		if ( ModelPictures.GetModel( path ) is not null )
			return (ModelPictures.SIZE, ModelPictures.SIZE);

		var name = Trim( path );

		if ( name.StartsWith( ICONS ) && icon_names.Value.Contains( name[ICONS.Length..] ) )
			return (ICON_SIZE, ICON_SIZE);

		if ( FindInstalled( path ) is { } installed )
			return (installed.Width, installed.Height);

		if ( !FileSystem.Mounted.FileExists( $"{OWN}{name}.png" ) )
			return FindThing( name ) is null ? null : (ModelPictures.SIZE, ModelPictures.SIZE);

		using var image = ReadOwn( name );
		return (image.Width, image.Height);
	}

	// returns the picture an installed gmod has by a path or on the material there, or null
	private static Texture FindInstalled( string name )
	{
		return InstalledGmod.FindTexture( name ) ?? InstalledGmod.FindMaterial( name )?.GetTexture( "g_tColor" );
	}

	// returns how an installed gmod's material by a path covers what is behind it, or null if there is none
	public static string[] FindLook( string name )
	{
		if ( InstalledGmod.FindMaterial( name ) is not { } source )
			return null;

		return new[] { ("F_ADDITIVE_BLEND", "additive"), ("F_ALPHA_TEST", "alphatest"), ("F_TRANSLUCENT", "translucent") }.Where( pair => source.GetFeature( pair.Item1 ) != 0 ).Select( pair => pair.Item2 ).ToArray();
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

	// returns what flat shapes with a material look like, which are plain without one, or null if its image is missing
	public Material FindShape( LuaMaterial material )
	{
		if ( material is { IsLens: true } )
			return (Material)(material.Shown ??= MakeLens( material ));

		var texture = material is null ? Texture.White : Find( material.Texture );

		if ( texture is null )
			return null;

		if ( material is { IsParticle: true } )
			return (Material)(material.Shown ??= MakeCard( material, texture ));

		var key = (texture, material?.IsAdditive ?? false);

		if ( shapes.TryGetValue( key, out var known ) )
			return known;

		var shape = Material.Create( $"lua shape {shapes.Count}", SHAPE_SHADER );
		shape.Set( "g_tColor", texture );
		shape.SetFeature( "F_USE_ADDITIVE_BLEND", key.Item2 ? 1 : 0 );
		return shapes[key] = shape;
	}

	// returns what bends light the way a material says, or null if it does not say how
	private Material MakeLens( LuaMaterial material )
	{
		if ( Find( Lua.Materials.FindBump( material ) ) is not { } bump )
			return null;

		var lens = Material.Create( $"lens {material.Name}", LENS_SHADER );
		lens.Set( "g_tBump", bump );
		lens.Set( "g_flStrength", material.GetNumber( "$refractamount", 0 ) );
		lens.Set( "g_flBlur", material.GetNumber( "$bluramount", 0 ) );
		return lens;
	}

	// returns what particles with a material look like
	private Material MakeCard( LuaMaterial material, Texture texture )
	{
		var card = Material.Create( $"particle {material.Name}", CARD_SHADER );
		card.Set( "g_tColor", texture );
		card.SetFeature( "F_USE_ADDITIVE_BLEND", material.IsAdditive ? 1 : 0 );
		card.Set( "g_flBrightness", material.GetNumber( "$overbrightfactor", 1 ) );
		card.Set( "g_flSelfBlend", material.GetNumber( "$addself", 0 ) );
		card.Set( "g_flSecondMode", material.Is( "$dualsequence" ) ? 1 + material.GetNumber( "$sequence_blend_mode", 0 ) : 0 );
		card.Set( "g_flKeepsBrighter", material.Is( "$maxlumframeblend1" ) ? 1 : 0 );
		card.Set( "g_flSoftDistance", material.Is( "$depthblend" ) ? material.GetNumber( "$depthblendscale", 50 ) : SOFT_DISTANCE );
		return card;
	}

	// returns what the same shapes look like when nothing can be in front of them, with what the material takes from each draw
	public (Material Material, RenderAttributes Attributes)? FindFrontShape( LuaMaterial material )
	{
		var texture = material is null ? Texture.White : Find( material.Texture );

		if ( texture is null )
			return null;

		var key = (texture, material?.IsAdditive ?? false);

		if ( !front_shapes.TryGetValue( key, out var attributes ) )
		{
			front_shapes[key] = attributes = new RenderAttributes();
			attributes.Set( "ShapeImage", texture );
			attributes.Set( "ShapeCovers", key.Item2 ? 0f : 1f );
		}

		return (front_material ??= Material.FromShader( FRONT_SHAPE_SHADER ), attributes);
	}

	// returns one of our own pictures as a surface for a gmod material whose files are not here, or null if there is none
	public Material FindStock( string name )
	{
		return Lua.Materials.Has( name ) && Lua.Materials.Find( name ) is var material && Find( material.Texture ) is { } picture ? StandInMaterials.FromPicture( picture, material ) : null;
	}

	// returns what covers an entity's own materials, or null if nothing does
	public Material FindSurface( LuaEntity entity )
	{
		return EntityApi.GetMaterial( Lua, entity ) is { Length: > 0 } name ? FindSurface( Lua.Materials.Find( name ) ) : null;
	}

	// returns what a material looks like on a model, or null for the model's own
	public Material FindSurface( LuaMaterial material )
	{
		if ( material is null || material.IsMissing && material.Name.Length == 0 )
			return null;

		if ( material.Shown is null )
			material.Shown = Repaint( material, Content.Materials.Find( material.Name ) ?? StandInMaterials.For( material.Texture?.Wanted ?? material.Name ) );

		return material.Shown as Material;
	}

	// returns a surface with the image lua gave its material, or as it is without one
	private Material Repaint( LuaMaterial material, Material surface )
	{
		if ( !material.IsRepainted || Find( material.Texture ) is not { } picture )
			return surface;

		if ( repainted.TryGetValue( (surface, picture), out var known ) )
			return known;

		var painted = repainted[(surface, picture)] = surface.CreateCopy( $"repainted {material.Name}" );
		painted.Set( "g_tColor", picture );
		SourceSurface.LightByPlace( painted );
		return painted;
	}

	// returns the colour of an image at a pixel
	public Color32 GetPixel( LuaTexture image, int x, int y )
	{
		if ( !bitmaps.TryGetValue( image, out var bitmap ) )
			bitmaps[image] = bitmap = Read( image ) ?? Find( image )?.GetBitmap( 0 );

		return bitmap is not null && x < bitmap.Width && y < bitmap.Height ? bitmap.GetPixel( x, y ).ToColor32() : default;
	}

	// has the pixels of an image read again when they are needed next
	public void Forget( LuaTexture image )
	{
		if ( bitmaps.Remove( image, out var bitmap ) )
			bitmap?.Dispose();
	}

	// returns a part of an image as a file, or null if it cannot be one of a kind
	public static byte[] Capture( Texture image, Rect area, string kind, int quality )
	{
		using var bitmap = image?.GetBitmap( 0 );

		if ( bitmap is null )
			return null;

		area = PaintList.Limit( area, new Rect( 0, 0, bitmap.Width, bitmap.Height ), default );

		if ( area.Width < 1 || area.Height < 1 )
			return null;

		using var part = bitmap.Crop( area );
		return kind switch
		{
			"jpeg" or "jpg" => part.ToJpg( Math.Clamp( quality, 0, 100 ) ),
			"png" => part.ToPng(),
			"rgba" => part.GetPixels32().SelectMany( pixel => new[] { pixel.r, pixel.g, pixel.b, pixel.a } ).ToArray(),
			"bgra" => part.GetPixels32().SelectMany( pixel => new[] { pixel.b, pixel.g, pixel.r, pixel.a } ).ToArray(),
			"rgb" => part.GetPixels32().SelectMany( pixel => new[] { pixel.r, pixel.g, pixel.b } ).ToArray(),
			_ => null
		};
	}

	private Texture Load( LuaTexture image )
	{
		if ( image.IsTarget )
			return Texture.CreateRenderTarget().WithSize( image.Width, image.Height ).WithFormat( ImageFormat.RGBA8888 ).Create();

		if ( ModelPictures.GetModel( image.Name ) is { } model )
			return Pictures.Find( model );

		if ( image.Name.StartsWith( AVATAR ) )
			return long.TryParse( Trim( image.Name )[AVATAR.Length..], out var id ) ? Texture.LoadAvatar( id, AVATAR_SIZE ) : null;

		if ( Content?.Materials.FindTexture( image.Name ) is { } texture )
			return texture;

		if ( FindInstalled( image.Name ) is { } installed )
			return installed;

		using var bitmap = Read( image );
		return bitmap?.ToTexture() ?? (FindThing( Trim( image.Name ) ) is { } thing ? Pictures.Find( thing ) : null);
	}

	// returns the model that a picture of something to spawn is taken of when the picture is not here, or null if it is of nothing known
	private string FindThing( string name )
	{
		if ( name.StartsWith( OLD_FOLDER ) )
			name = name[OLD_FOLDER.Length..];

		if ( !name.StartsWith( THINGS ) )
			return null;

		var class_name = name[THINGS.Length..];
		var model = SpawnList.FindModel( Lua, class_name );

		if ( !Content.Models.Has( model ) && SpawnList.WEAPONS.Has( Lua, class_name ) && StandIn.ForWeapon( class_name, model ) is { } weapon )
			return weapon.WorldModel.ResourcePath;

		return model.Length > 0 ? model : null;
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
