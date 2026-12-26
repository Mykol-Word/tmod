using System;

// turns source engine materials into s&box ones, keeping each for as long as the game runs
public sealed class ContentMaterials
{
	private const string LENS_SHADER = "shaders/source_lens.shader";
	private const string SCROLL = "texturescroll";
	private const string FLAT = "materials/default/default_normal.tga";
	private const float GAMMA = 2.2f;
	private const float USUAL_DETAIL_SCALE = 4;
	private const float DULL = 0.85f;
	private const float SHINIEST = 0.15f;
	private const float REFLECTIVE = 0.3f;
	private const float LIGHT_PACKING = 3f;
	private const float USUAL_REFRACTION = 2f;
	private const float BLUR_SHARE = 0.5f;
	private const float DEFAULT_EXPONENT = 5f;
	private const float SMOOTHEST_EXPONENT = 150f;

	private readonly ContentFiles files;
	private readonly Dictionary<string, Material> materials = new();
	private readonly Dictionary<string, Texture> textures = new();
	private readonly HashSet<string> coloured = new();
	private readonly HashSet<string> logged = new();

	// finds a picture of our own for a material whose files are not here
	public Func<string, Material> FindStock { get; set; }

	public ContentMaterials( ContentFiles files )
	{
		this.files = files;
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
			textures[name] = texture = Try( name, () => MakeTexture( name ) ?? InstalledGmod.FindTexture( name ) );

		return texture;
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
		material.Set( "g_tColor", color );
		material.Set( "g_tNormal", FindTexture( source.GetTexture( "$bumpmap" ) ?? source.GetTexture( "$normalmap" ) ) ?? Texture.Load( FLAT ) );
		material.Set( "g_vTint", ReadTint( source ) );
		material.Set( "g_vScroll", ReadScroll( source, "$basetexturetransform" ) );
		material.Set( "g_flTintFromAlpha", source.Is( "$blendtintbybasealpha" ) ? 1f : 0f );

		if ( MaterialProxies.HasColour( source ) )
		{
			coloured.Add( name );
			material.Set( "g_flTintFromEntity", 1f );
		}

		// what the shader calls a map of the light from each of source's three directions
		if ( source.Is( "$ssbump" ) )
		{
			material.Set( "g_flNormalPacking", LIGHT_PACKING );
			material.Set( "g_flNormalPackingB", LIGHT_PACKING );
		}

		SetLook( material, source );
		SetShine( material, source );

		if ( source.Shader == "worldvertextransition" && FindTexture( source.GetTexture( "$basetexture2" ) ) is { } second )
		{
			var mask = FindTexture( source.GetTexture( "$blendmodulatetexture" ) );
			material.Set( "g_tColorB", second );
			material.Set( "g_tNormalB", FindTexture( source.GetTexture( "$bumpmap2" ) ) ?? Texture.Load( FLAT ) );

			if ( source.GetTexture( "$bumpmap2" ) is null )
				material.Set( "g_flNormalPackingB", 0f );

			material.Set( "g_tBlendMask", mask ?? Texture.White );
			material.Set( "g_flHasBlendMask", mask is null ? 0f : 1f );
			material.SetFeature( "F_USE_BLEND_LAYER", 1 );
		}

		// other ways to mix the pattern in are for unlit and glowing surfaces
		if ( source.GetNumber( "$detailblendmode", 0 ) == 0 && FindTexture( source.GetTexture( "$detail" ) ) is { } detail )
		{
			var scale = source.GetNumbers( "$detailscale" );
			material.Set( "g_tDetail", detail );
			material.Set( "g_vDetailScale", scale.Length == 0 ? new Vector2( USUAL_DETAIL_SCALE ) : new Vector2( scale[0], scale[^1] ) );
			material.Set( "g_flDetailStrength", source.GetNumber( "$detailblendfactor", 1 ) );
			material.SetFeature( "F_USE_DETAIL", 1 );
		}

		return material;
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
		material.Set( "g_tColor", color );
		material.Set( "g_tNormal", source.GetTexture( "g_tNormal" ) ?? Texture.Load( FLAT ) );
		material.Set( "g_flRoughnessDull", DULL );
		material.Set( "g_flRoughnessShiny", DULL );
		material.SetFeature( "F_USE_UNLIT", source.ShaderName.Contains( "unlit" ) ? 1 : 0 );

		if ( source.GetFeature( "F_ADDITIVE_BLEND" ) != 0 )
			material.SetFeature( "F_USE_ADDITIVE_BLEND", 1 );
		else if ( source.GetFeature( "F_ALPHA_TEST" ) != 0 )
			material.SetFeature( "F_USE_ALPHA_TEST", 1 );
		else if ( source.GetFeature( "F_TRANSLUCENT" ) != 0 )
			material.SetFeature( "F_USE_TRANSLUCENT", 1 );

		if ( source.GetTexture( "g_tColor2" ) is { } second )
		{
			material.Set( "g_tColorB", second );
			material.Set( "g_tNormalB", source.GetTexture( "g_tNormal2" ) ?? Texture.Load( FLAT ) );
			material.Set( "g_tBlendMask", Texture.White );
			material.SetFeature( "F_USE_BLEND_LAYER", 1 );
		}

		if ( source.GetTexture( "g_tDetail" ) is { } detail )
		{
			material.Set( "g_tDetail", detail );
			material.Set( "g_vDetailScale", new Vector2( USUAL_DETAIL_SCALE ) );
			material.Set( "g_flDetailStrength", 1f );
			material.SetFeature( "F_USE_DETAIL", 1 );
		}

		return material;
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
	private static void SetLook( Material material, VmtFile source )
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

	// sets how rough and bright the material is from what source used for highlights and reflections
	private static void SetShine( Material material, VmtFile source )
	{
		var is_phong = source.Is( "$phong" );
		var is_reflective = source.GetTexture( "$envmap" ) is not null;
		var shiny = DULL;

		if ( is_phong )
			shiny = MathX.Lerp( DULL, SHINIEST, MathF.Sqrt( source.GetNumber( "$phongexponent", DEFAULT_EXPONENT ) / SMOOTHEST_EXPONENT ).Clamp( 0, 1 ) );
		else if ( is_reflective )
			shiny = REFLECTIVE;

		var from_color = source.Is( "$basealphaenvmapmask" ) || source.Is( "$basemapalphaphongmask" );
		var from_normal = source.GetTexture( "$bumpmap" ) is not null && (is_phong || source.Is( "$normalmapalphaenvmapmask" ));

		// source reads this mask upside down
		material.Set( "g_flRoughnessDull", from_color && source.Is( "$basealphaenvmapmask" ) ? shiny : DULL );
		material.Set( "g_flRoughnessShiny", from_color && source.Is( "$basealphaenvmapmask" ) ? DULL : shiny );
		material.Set( "g_flShineSource", from_color ? 2f : from_normal ? 1f : 0f );

		if ( source.Is( "$selfillum" ) )
			material.Set( "g_vGlowTint", Vector3.One );
	}

	// returns the colour a material multiplies its texture by
	private static Vector3 ReadTint( VmtFile source )
	{
		var numbers = source.GetNumbers( source.Get( "$color2" ) != "" ? "$color2" : "$color" );
		return numbers.Length < 3 ? Vector3.One : ToLinear( new Vector3( numbers[0], numbers[1], numbers[2] ) );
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

	private Texture MakeTexture( string name )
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

		return Texture.Create( source.Width, source.Height, format )
			.WithName( $"gmod/{name}" )
			.WithStaticUsage()
			.WithMips( source.Mips )
			.WithData( source.GetPixels() )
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
