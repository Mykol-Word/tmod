using System;
using System.Collections.Concurrent;

// turns source engine materials into s&box ones, keeping each for as long as the game runs
public sealed class ContentMaterials
{
	// a texture as its file has it, not yet on the graphics card
	public sealed record Picture( string Name, int Width, int Height, ImageFormat Format, int Mips, byte[] Pixels );

	private const string LENS_SHADER = "shaders/source_lens.shader";
	private const string SCROLL = "texturescroll";
	private const string FLAT = "materials/default/default_normal.tga";
	private const float GAMMA = 2.2f;
	private const float USUAL_DETAIL_SCALE = 4;
	private const float USUAL_REFRACTION = 2f;
	private const float BLUR_SHARE = 0.5f;
	private const float USUAL_EXPONENT = 5f;
	private const float USUAL_WATER_DEPTH = 384;
	private const float USUAL_ALPHA_REFERENCE = 0.5f;

	// the settings of a material that name its textures
	private static readonly string[] TEXTURES = ["$basetexture", "$bumpmap", "$normalmap", "$envmapmask", "$basetexture2", "$bumpmap2", "$blendmodulatetexture", "$detail"];

	// which alpha s&box's version of a material takes its shine mask from
	private const int BASE_MASK = 1;
	private const int NORMAL_MASK = 2;

	private readonly ContentFiles files;
	private readonly Dictionary<string, Material> materials = new();
	private readonly ConcurrentDictionary<string, Texture> textures = new();
	private readonly HashSet<string> coloured = new();
	private readonly HashSet<string> logged = new();

	// finds a picture of our own for a material whose files are not here
	public Func<string, Material> FindStock { get; set; }

	// materials out of the packages of an installed gmod, read when a model needs them
	public MemoryFiles Scripts { get; } = new();

	public ContentMaterials( ContentFiles files )
	{
		this.files = files;
		files.Add( Scripts );
	}

	// returns a material by its path under materials, or null if neither its files nor a picture of our own are here
	public Material Find( string name )
	{
		if ( !materials.TryGetValue( name, out var material ) )
			materials[name] = material = Try( name, () => Make( name ) ?? Adopt( GetOriginal( name ) ) ?? FindStock?.Invoke( name ) );

		return material;
	}

	// returns a texture by its path under materials, or null if it is not here
	public Texture FindTexture( string name )
	{
		if ( name is null )
			return null;

		if ( !textures.TryGetValue( name, out var texture ) )
			textures[name] = texture = Try( name, () => ReadPicture( name ) is { } picture ? MakeTexture( picture ) : InstalledGmod.FindTexture( name ) );

		return texture;
	}

	// returns what the depths of a water material look like, or null if it is not here
	public WaterLook FindWater( string name )
	{
		if ( VmtFile.Load( name, files ) is { } source )
		{
			var colour = source.GetNumbers( "$fogcolor" ) is { Length: 3 } numbers ? (Color?)ReadColour( numbers ) : null;
			return new WaterLook( colour, source.GetNumber( "$fogstart", 0 ), source.GetNumber( "$fogend", USUAL_WATER_DEPTH ) );
		}

		if ( InstalledGmod.FindMaterial( GetOriginal( name ) ) is not { } installed || GetNumber( installed, "g_flSourceFogEnd" ) is not (> 0 and var end) )
			return null;

		var fog = installed.GetVector4( "g_vSourceFogColor" );
		return new WaterLook( new Color( fog.x, fog.y, fog.z ), GetNumber( installed, "g_flSourceFogStart" ), end );
	}

	// returns true if a material's colour depends on the entity it is on
	public bool IsColoured( string name )
	{
		return coloured.Contains( name );
	}

	private Material Make( string name )
	{
		if ( VmtFile.Load( name, files ) is not { } source )
			return null;

		if ( source.Shader == "refract" )
			return MakeLens( name, source );

		if ( FindTexture( source.GetTexture( "$basetexture" ) ) is not { } color )
			return null;

		var material = SourceSurface.Create( $"gmod/{name}" );
		Read( source, color ).Apply( material );
		SetCover( material, source );

		if ( MaterialProxies.HasColour( source ) )
		{
			coloured.Add( name );
			material.Set( "g_flTintFromEntity", 1f );
		}

		if ( MaterialProxies.HasGlow( source ) )
		{
			coloured.Add( name );
			material.Set( "g_flGlowFromEntity", 1f );
		}

		return material;
	}

	// returns the look a material's settings ask for
	private SurfaceLook Read( VmtFile source, Texture color )
	{
		var place = TextureTransform.Parse( source.Get( "$basetexturetransform" ) );
		var has_layer = source.Shader == "worldvertextransition";
		var scale = source.GetNumbers( "$detailscale" ) is { Length: > 0 } numbers ? numbers : [USUAL_DETAIL_SCALE];
		var is_phong = source.Is( "$phong" );
		var from_color = source.Is( "$basealphaenvmapmask" ) || source.Is( "$basemapalphaphongmask" );
		var from_normal = source.GetTexture( "$bumpmap" ) is not null && (is_phong || source.Is( "$normalmapalphaenvmapmask" ));
		var picture = FindTexture( source.GetTexture( "$envmapmask" ) );

		return new SurfaceLook
		{
			Color = color,
			Normal = FindTexture( source.GetTexture( "$bumpmap" ) ?? source.GetTexture( "$normalmap" ) ),
			Place = place,
			Scroll = ReadScroll( source, "$basetexturetransform" ),
			Tint = ReadTint( source ),
			IsTintFromAlpha = source.Is( "$blendtintbybasealpha" ),
			IsBumpLight = source.Is( "$ssbump" ),
			LayerColor = has_layer ? FindTexture( source.GetTexture( "$basetexture2" ) ) : null,
			LayerNormal = FindTexture( source.GetTexture( "$bumpmap2" ) ),
			LayerMask = FindTexture( source.GetTexture( "$blendmodulatetexture" ) ),
			LayerPlace = TextureTransform.Parse( source.Get( "$basetexturetransform2" ) ),
			Detail = FindTexture( source.GetTexture( "$detail" ) ),
			DetailPlace = (source.Get( "$detailtexturetransform" ) is { Length: > 0 } own ? TextureTransform.Parse( own ) : place).Scale( scale[0], scale[^1] ),
			DetailStrength = source.GetNumber( "$detailblendfactor", 1 ),
			DetailTint = ReadColour( source.GetNumbers( "$detailtint" ) ),
			DetailMode = (SurfaceLook.DetailKind)source.GetNumber( "$detailblendmode", 0 ),
			Reflection = source.GetTexture( "$envmap" ) is null ? 0 : GetStrength( ReadColour( source.GetNumbers( "$envmaptint" ) ) ),
			IsPhong = is_phong,
			PhongExponent = source.GetNumber( "$phongexponent", USUAL_EXPONENT ),
			ShineMask = from_color ? SurfaceLook.MaskKind.ColorAlpha : from_normal ? SurfaceLook.MaskKind.NormalAlpha : picture is not null ? SurfaceLook.MaskKind.Picture : SurfaceLook.MaskKind.None,

			// source reads this mask upside down
			IsMaskInverted = source.Is( "$basealphaenvmapmask" ),
			MaskPicture = picture,
			Glow = source.Is( "$selfillum" ) ? ReadColour( source.GetNumbers( "$selfillumtint" ) ) : Vector3.Zero
		};
	}

	// returns a surface that bends what is behind it, or null if the picture of how is not here
	private Material MakeLens( string name, VmtFile source )
	{
		if ( (FindTexture( source.GetTexture( "$normalmap" ) ) ?? FindTexture( source.GetTexture( "$bumpmap" ) )) is not { } bump )
			return null;

		var tint = source.GetNumbers( "$refracttint" );
		var material = Material.Create( $"gmod/{name}", LENS_SHADER );
		material.Set( "g_tNormal", bump );
		material.Set( "g_vTint", tint.Length < 3 ? Vector3.One : ToLinear( new Vector3( tint[0], tint[1], tint[2] ) ) );
		material.Set( "g_flStrength", source.GetNumber( "$refractamount", USUAL_REFRACTION ) );
		material.Set( "g_flBlur", source.GetNumber( "$bluramount", 0 ) * BLUR_SHARE );
		material.Set( "g_vScroll", ReadScroll( source, "$bumptransform" ) );
		material.SetFeature( "F_RENDER_BACKFACES", source.Is( "$nocull" ) ? 1 : 0 );
		return material;
	}

	// returns how many times a second one of a material's textures passes by
	private static Vector2 ReadScroll( VmtFile source, string transform )
	{
		foreach ( var proxy in source.Proxies.Where( proxy => proxy.Name.Equals( SCROLL, StringComparison.OrdinalIgnoreCase ) ) )
		{
			if ( !proxy.Get( "texturescrollvar" ).Equals( transform, StringComparison.OrdinalIgnoreCase ) )
				continue;

			var angle = proxy.Get( "texturescrollangle" ).ToFloat().DegreeToRadian();
			return new Vector2( MathF.Cos( angle ), MathF.Sin( angle ) ) * proxy.Get( "texturescrollrate" ).ToFloat();
		}

		return Vector2.Zero;
	}

	// returns a surface with the textures of a material of an installed gmod, or null if there is none with a picture
	private static Material Adopt( string name )
	{
		if ( InstalledGmod.FindMaterial( name ) is not { } source || source.GetTexture( "g_tColor" ) is not { } color )
			return null;

		var material = SourceSurface.Create( $"installed {name}" );
		ReadInstalled( source, color ).Apply( material );
		material.SetFeature( "F_USE_UNLIT", source.ShaderName.Contains( "unlit" ) ? 1 : 0 );
		material.SetFeature( "F_RENDER_BACKFACES", source.GetFeature( "F_RENDER_BACKFACES" ) );
		material.Set( "g_flOpacityScale", GetNumber( source, "g_flSourceAlpha" ) );

		if ( source.GetFeature( "F_ADDITIVE_BLEND" ) != 0 )
		{
			material.SetFeature( "F_USE_ADDITIVE_BLEND", 1 );
		}
		else if ( source.GetFeature( "F_ALPHA_TEST" ) != 0 )
		{
			material.SetFeature( "F_USE_ALPHA_TEST", 1 );
			material.Set( "g_flAlphaTestReference", GetNumber( source, "g_flSourceAlphaTestReference" ) is > 0 and var reference ? reference : USUAL_ALPHA_REFERENCE );
		}
		else if ( source.GetFeature( "F_TRANSLUCENT" ) != 0 )
		{
			material.SetFeature( "F_USE_TRANSLUCENT", 1 );
		}

		return material;
	}

	// returns a number of a material, which the engine only tells as part of four
	private static float GetNumber( Material source, string name )
	{
		return source.GetVector4( name ).x;
	}

	// returns the look of a material that s&box made from an installed gmod's
	private static SurfaceLook ReadInstalled( Material source, Texture color )
	{
		TextureTransform GetPlace( string name )
		{
			var (u, v) = (source.GetVector4( $"g_vSource{name}TransformU" ), source.GetVector4( $"g_vSource{name}TransformV" ));
			return u == default && v == default ? TextureTransform.Identity : new TextureTransform( new( u.x, u.y, u.z ), new( v.x, v.y, v.z ) );
		}

		Vector3 GetColour( string name )
		{
			var colour = source.GetVector4( name );
			return new Vector3( colour.x, colour.y, colour.z );
		}

		bool Is( string name )
		{
			return GetNumber( source, name ) > 0;
		}

		var is_phong = Is( "g_flSourcePhong" );
		var mask = GetNumber( source, is_phong ? "g_nSourcePhongMask" : "g_nSourceEnvMask" );

		return new SurfaceLook
		{
			Color = color,
			Normal = source.GetTexture( "g_tNormal" ),
			Place = GetPlace( "Base" ),
			Tint = GetColour( "g_vSourceColorTint" ),
			IsTintFromAlpha = Is( "g_flSourceBlendTintByBaseAlpha" ),
			IsBumpLight = Is( "g_flSourceSsBump" ),
			LayerColor = source.GetTexture( "g_tColor2" ),
			LayerNormal = source.GetTexture( "g_tNormal2" ),
			LayerMask = Is( "g_flSourceHasBlendModulate" ) ? source.GetTexture( "g_tBlendModulate" ) : null,
			LayerPlace = GetPlace( "Base2" ),
			Detail = source.GetTexture( "g_tDetail" ),
			DetailPlace = GetPlace( "Detail" ),
			DetailStrength = GetNumber( source, "g_flSourceDetailBlendFactor" ),
			DetailTint = GetColour( "g_vSourceDetailTint" ),
			DetailMode = (SurfaceLook.DetailKind)GetNumber( source, "g_nSourceDetailMode" ),
			Reflection = Is( "g_flSourceEnvMap" ) ? GetStrength( GetColour( "g_vSourceEnvTint" ) ) : 0,
			IsPhong = is_phong,
			PhongExponent = GetNumber( source, "g_flSourcePhongExponent" ) is > 0 and var exponent ? exponent : USUAL_EXPONENT,
			ShineMask = mask == BASE_MASK ? SurfaceLook.MaskKind.ColorAlpha : mask == NORMAL_MASK ? SurfaceLook.MaskKind.NormalAlpha : Is( "g_flSourceHasEnvMask" ) ? SurfaceLook.MaskKind.Picture : SurfaceLook.MaskKind.None,
			IsMaskInverted = !is_phong && mask == BASE_MASK,
			MaskPicture = source.GetTexture( "g_tEnvMask" ),
			Glow = Is( "g_flSourceSelfIllum" ) ? GetColour( "g_vSourceSelfIllumTint" ) : Vector3.Zero
		};
	}

	// returns the material that one a map keeps for a single place was made from, like maps/gm_x/brick/wall_10_20_-30
	private static string GetOriginal( string name )
	{
		var parts = name.Split( '/' );

		if ( parts.Length < 3 || parts[0] != "maps" )
			return name;

		var words = parts[^1].Split( '_' );
		var is_placed = words.Length > 3 && words[^3..].All( word => int.TryParse( word, out _ ) );
		return string.Join( '/', [.. parts[2..^1], is_placed ? string.Join( '_', words[..^3] ) : parts[^1]] );
	}

	// sets how the material covers what is behind it
	private static void SetCover( Material material, VmtFile source )
	{
		material.SetFeature( "F_RENDER_BACKFACES", source.Is( "$nocull" ) ? 1 : 0 );
		material.SetFeature( "F_USE_UNLIT", source.Shader.StartsWith( "unlit" ) || source.Shader is "sprite" or "cable" ? 1 : 0 );
		material.Set( "g_flOpacityScale", source.GetNumber( "$alpha", 1 ) );

		if ( source.Is( "$additive" ) )
		{
			material.SetFeature( "F_USE_ADDITIVE_BLEND", 1 );
		}
		else if ( source.Is( "$alphatest" ) )
		{
			material.SetFeature( "F_USE_ALPHA_TEST", 1 );
			material.Set( "g_flAlphaTestReference", source.GetNumber( "$alphatestreference", 0.5f ) );
		}
		else if ( source.Is( "$translucent" ) || source.GetNumber( "$alpha", 1 ) < 1 )
		{
			material.SetFeature( "F_USE_TRANSLUCENT", 1 );
		}
	}

	// returns the colour a material multiplies its texture by
	private static Vector3 ReadTint( VmtFile source )
	{
		return ReadColour( source.GetNumbers( source.Get( "$color2" ) != "" ? "$color2" : "$color" ) );
	}

	// returns a colour out of a material's numbers, where a single one is grey and none are white
	private static Vector3 ReadColour( float[] numbers )
	{
		if ( numbers.Length == 0 )
			return Vector3.One;

		return ToLinear( numbers.Length < 3 ? new Vector3( numbers[0] ) : new Vector3( numbers[0], numbers[1], numbers[2] ) );
	}

	// returns how strong the strongest part of a colour is
	private static float GetStrength( Vector3 colour )
	{
		return MathF.Max( colour.x, MathF.Max( colour.y, colour.z ) );
	}

	// returns a colour the way light adds up, as source does with the ones in materials
	public static Vector3 ToLinear( Vector3 colour )
	{
		return new Vector3( ToLinear( colour.x ), ToLinear( colour.y ), ToLinear( colour.z ) );
	}

	private static float ToLinear( float value )
	{
		return value is > 0 and < 1 ? MathF.Pow( value, GAMMA ) : value;
	}

	// returns the pictures of a material that are not in use yet, which any thread may read
	public List<Picture> ReadPictures( string name )
	{
		return Try( name, () => VmtFile.Load( name, files ) is { } source
			? TEXTURES.Select( source.GetTexture ).Where( texture => texture is not null && !textures.ContainsKey( texture ) ).Distinct().Select( ReadPicture ).Where( picture => picture is not null ).ToList()
			: null ) ?? new();
	}

	// makes a picture that was read earlier ready for the materials that use it
	public void Add( Picture picture )
	{
		if ( !textures.ContainsKey( picture.Name ) )
			textures[picture.Name] = MakeTexture( picture );
	}

	private Picture ReadPicture( string name )
	{
		if ( files.Read( $"materials/{name}.vtf" ) is not { } contents )
			return null;

		var source = new VtfFile( contents );
		var format = source.Format switch
		{
			VtfFormat.Dxt1 or VtfFormat.Dxt1Alpha => ImageFormat.DXT1,
			VtfFormat.Dxt3 => ImageFormat.DXT3,
			VtfFormat.Dxt5 => ImageFormat.DXT5,
			_ => ImageFormat.RGBA8888
		};

		return new Picture( name, source.Width, source.Height, format, source.Mips, source.GetPixels() );
	}

	private static Texture MakeTexture( Picture picture )
	{
		return Texture.Create( picture.Width, picture.Height, picture.Format )
			.WithName( $"gmod/{picture.Name}" )
			.WithStaticUsage()
			.WithMips( picture.Mips )
			.WithData( picture.Pixels )
			.Finish();
	}

	// returns what is made, or null with a log if the file is malformed
	private T Try<T>( string name, Func<T> make ) where T : class
	{
		try
		{
			return make();
		}
		catch ( Exception error )
		{
			if ( logged.Add( name ) )
				Log.Warning( $"could not read {name}: {error.Message}" );

			return null;
		}
	}
}
