using System;

// picks shipped surfaces to show in place of materials whose files are not here
public static class StandInMaterials
{
	private const string PLAIN = "materials/default/white.vmat";
	private const string GLASS = "materials/sbox/glass/glass_a.vmat";
	private const string WATER = "materials/water/water_clear.vmat";
	private const string FLAT = "materials/default/default_normal.tga";
	private const float DULL = 0.85f;
	private const float SHINY = 0.3f;
	private const float GLOSSY = 0.12f;
	private const float SHINY_METALNESS = 0.35f;
	private const string PICTURES = "textures/walls/";
	private const string PLANTS = "textures/plants/";
	private const float LEAF_EDGE = 0.35f;
	private const string WEAPONS = "models/weapons/";
	private static readonly Vector3 GUN_METAL = new( 0.035f, 0.036f, 0.04f );

	// a colour that keeps what nothing is known of from standing out
	private static readonly Vector3 UNKNOWN = new( 0.11f, 0.115f, 0.12f );
	private static readonly string[] OPENINGS = ["door", "window"];
	private const string FACADE = "_template";
	private const int PICTURE_SIZE = 512;
	private const int DOOR_WIDTH = 256;
	private const int SMALL = 32;
	private const float BRIGHTEST = 4;

	// what the shader calls a shine mask in the colour's alpha
	private const float COLOUR_ALPHA = 2;

	// how shipped normal maps are packed, as the shader numbers it
	private enum NormalPacking
	{
		Plain,
		Flat,
		Rough
	}

	// a surface's textures, either of a shipped material or by the start of their own names, how it shines, how much of a gmod texture one of our pictures covers in pixels, and whether its alpha cuts holes
	private sealed record Look( string Source, string Layer = "", float Roughness = DULL, float Metalness = 0, NormalPacking Packing = NormalPacking.Rough, int Width = 0, int Height = 0, bool IsCutOut = false )
	{
		public bool IsPicture => Width > 0;
	}

	private static readonly Look CONCRETE = new( "materials/sbox/ceiling/ceiling_plaster_01.vmat" );
	private static readonly Look SMOOTH_CONCRETE = new( "materials/sbox/floor/concrete_glossy_used_blend.vmat", "B" );
	private static readonly Look ROUGH_CONCRETE = new( "materials/sbox/wall/concrete_rough_a.vmat" );
	private static readonly Look BLOCKS = new( "materials/sbox/wall/block_c.vmat" );
	private static readonly Look BRICK = new( "materials/sbox/wall/wall_brick_b_blend_dirt.vmat", "B" );
	private static readonly Look PLASTER = new( "materials/sbox/wall/concrete_painted_a.vmat" );
	private static readonly Look CEILING_TILES = new( "materials/sbox/ceiling/ceiling_tiles_a.vmat" );
	private static readonly Look FLOOR_TILES = new( "materials/sbox/floor/tile_c.vmat" );
	private static readonly Look TILES = new( "materials/sbox/floor/tile_a.vmat" );
	private static readonly Look FLOORBOARDS = new( "materials/sbox/floor/wooden_flooring_c.vmat" );
	private static readonly Look PLANKS = new( "materials/sbox/floor/wooden_flooring_b2.vmat" );
	private static readonly Look ROOFING = new( "materials/sbox/roof/roof_bitumen_panels.vmat", "A" );
	private static readonly Look CORRUGATED = new( "materials/sbox/metal/corrugated_wall_b_rust_blend.vmat", "A", Metalness: 0.5f );
	private static readonly Look GRATED = new( "materials/sbox/floor/floor_steel_diamond_plate_blend_a.vmat", "A", Metalness: 0.5f );
	private static readonly Look STEEL = new( "materials/construction/steel/steel.vmat", "", 0.5f, 0.5f, Packing: NormalPacking.Plain );
	private static readonly Look PLASTIC = new( "materials/construction/tiles/generic_tiles.vmat" );
	private static readonly Look GRASS = new( "textures/ground/grass", Packing: NormalPacking.Flat );
	private static readonly Look DIRT = new( "textures/ground/dirt" );
	private static readonly Look ROCK = new( "textures/ground/rock", Packing: NormalPacking.Flat );

	private static readonly Look BARK = MakePlant( "bark" );
	private static readonly Look LEAVES = MakePlant( "leaves", true );
	private static readonly Look NEEDLES = MakePlant( "needles", true );

	private static readonly Look PAVEMENT = MakePicture( "pavement" );
	private static readonly Look CARPET = MakePicture( "carpet" );
	private static readonly Look WINDOW = MakePicture( "window" );
	private static readonly Look METAL_DOOR = MakePicture( "door_metal", DOOR_WIDTH );
	private static readonly Look WOODEN_DOOR = MakePicture( "door_wood", DOOR_WIDTH );

	// fronts of houses, of which each picture is one storey
	private static readonly Look[] FACADES = [MakePicture( "facade_plaster" ), MakePicture( "facade_brick" ), MakePicture( "facade_panel" )];

	// see through surfaces keep the shipped material as it is
	private static readonly (string Word, string Material)[] CLEAR =
	{
		("glass", GLASS),
		("window", GLASS),
		("water", WATER)
	};

	private static readonly (string Word, Look Look)[] GROUND =
	{
		("grass", GRASS),
		("dirt", DIRT),
		("mud", DIRT),
		("sand", DIRT),
		("gravel", DIRT),
		("soil", DIRT),
		("forest", DIRT),
		("rock", ROCK),
		("cliff", ROCK)
	};

	// the first word found in a material's name decides, so the more telling ones come first
	private static readonly (string Word, Look Look)[] SURFACES =
	[
		("trunk", BARK),
		("bark", BARK),
		("needle", NEEDLES),
		("pine_branch", NEEDLES),
		("leaves", LEAVES),
		("branch", LEAVES),
		("hedge", LEAVES),
		("bush", LEAVES),
		("shrub", LEAVES),
		("foliage", LEAVES),
		("doorframe", STEEL),
		("wooddoor", WOODEN_DOOR),
		("door", METAL_DOOR),
		("carpet", CARPET),
		("pavement", PAVEMENT),
		("sidewalk", PAVEMENT),
		("curb", PAVEMENT),
		("brick", BRICK),
		("ceilingtile", CEILING_TILES),
		("plasticceiling", CEILING_TILES),
		("tilefloor", FLOOR_TILES),
		("tile", TILES),
		("woodfloor", FLOORBOARDS),
		("wood", PLANKS),
		("crate", PLANKS),
		("roof", ROOFING),
		("plaster", PLASTER),
		("wallpaper", PLASTER),
		("stucco", PLASTER),
		("cinder", BLOCKS),
		("block", BLOCKS),
		("concretefloor", SMOOTH_CONCRETE),
		("concrete", CONCRETE),
		("stone", ROUGH_CONCRETE),
		.. GROUND,
		("asphalt", ROCK),
		("road", ROCK),
		("hunter/", PLASTIC),
		("plastic", PLASTIC),
		("corrugated", CORRUGATED),
		("metalroof", CORRUGATED),
		("grate", GRATED),
		("metalfloor", GRATED),
		("metal", STEEL),
		("steel", STEEL),
		("combine", STEEL),
		("props_phx", STEEL),
		("xqm", STEEL),
		("mechanics", STEEL),
		("sf_plate", STEEL),
		("vehicle", STEEL),
		("train", STEEL),
		("pipe", STEEL),
		("fence", STEEL),
		("rail", STEEL),
		("building", CONCRETE)
	];

	// copies are kept for good, since the engine gives the name of a freed copy to the next material it loads
	private static readonly Dictionary<(string, Color32?), Material> materials = new();
	private static readonly Dictionary<Texture, Vector3> averages = new();

	// returns a surface that suits a material's name, in its own colour
	public static Material For( string name )
	{
		if ( FindClear( name ) is { } clear )
			return Material.Load( clear );

		return name.Contains( WEAPONS, StringComparison.OrdinalIgnoreCase ) ? Get( STEEL, null, GUN_METAL ) : Find( SURFACES, name ) is { } look ? Get( look, null, null ) : Get( STEEL, null, UNKNOWN );
	}

	// returns a surface with one of our own pictures on it, with the look its material asks for
	public static Material FromPicture( Texture picture, LuaMaterial source )
	{
		var key = ($"picture {source.Name}", (Color32?)null);

		if ( materials.TryGetValue( key, out var material ) )
			return material;

		materials[key] = material = SourceSurface.Create( $"picture {source.Name}" );
		material.Set( "g_tColor", picture );
		material.Set( "g_tNormal", Texture.Load( FLAT ) );
		material.Set( "g_flRoughnessDull", source.Is( "$envmap" ) ? SHINY : DULL );
		material.Set( "g_flRoughnessShiny", source.Is( "$envmap" ) ? SHINY : DULL );
		material.Set( "g_flMetalness", source.Is( "$envmap" ) && !source.Is( "$translucent" ) ? SHINY_METALNESS : 0 );
		material.SetFeature( "F_RENDER_BACKFACES", source.Is( "$nocull" ) ? 1 : 0 );

		if ( source.Is( "$selfillum" ) )
			material.Set( "g_vGlowTint", Vector3.One );

		if ( source.IsAdditive )
			material.SetFeature( "F_USE_ADDITIVE_BLEND", 1 );
		else if ( source.Is( "$translucent" ) )
			material.SetFeature( "F_USE_TRANSLUCENT", 1 );
		else if ( source.Is( "$alphatest" ) )
			material.SetFeature( "F_USE_ALPHA_TEST", 1 );

		return material;
	}

	// returns a surface of one colour
	public static Material Plain( Color colour )
	{
		var key = (PLAIN, (Color32?)colour);

		if ( !materials.TryGetValue( key, out var material ) )
		{
			materials[key] = material = Material.Load( PLAIN ).CreateCopy();
			material.Set( "g_vColorTint", colour );
		}

		return material;
	}

	// returns a surface that suits a map's material on walls or on floors and roofs, with the average colour the map gives for it in linear light
	public static Material For( BspMaterial source, bool is_flat )
	{
		var (name, average) = (source.Name, (Vector3)source.Colour);

		if ( FindOpening( source ) is { } opening )
			return is_flat ? Get( CONCRETE, null, average ) : Get( opening, null, average, GetTiles( opening, source ) );

		if ( FindClear( name ) is { } clear )
			return Material.Load( clear );

		// ground that is named after two kinds turns from one to the other
		var grounds = GROUND.Select( ground => (Place: name.IndexOf( ground.Word, StringComparison.OrdinalIgnoreCase ), ground.Look) )
			.Where( ground => ground.Place >= 0 )
			.OrderBy( ground => ground.Place )
			.Select( ground => ground.Look )
			.Distinct()
			.ToList();

		if ( grounds.Count > 1 )
			return Get( grounds[0], grounds[1], average );

		var look = Find( SURFACES, name ) ?? CONCRETE;
		return Get( look, null, average, GetTiles( look, source ) );
	}

	// returns a surface for a picture a map lays over others, or null if nothing suits it
	public static Material ForOverlay( BspMaterial source )
	{
		if ( StandInOverlays.Find( source.Name, (float)source.Width / Math.Max( 1, source.Height ) ) is not { } overlay )
			return OPENINGS.Any( word => source.Name.Contains( word, StringComparison.OrdinalIgnoreCase ) ) ? For( source, false ) : null;

		var key = ($"overlay {source.Name}", (Color32?)null);

		if ( materials.TryGetValue( key, out var material ) )
			return material;

		materials[key] = material = SourceSurface.Create( $"overlay {source.Name}" );
		material.Set( "g_tColor", overlay.Picture );
		material.Set( "g_tNormal", Texture.Load( FLAT ) );
		material.Set( "g_vTint", overlay.IsTinted ? Divide( source.Colour, GetAverage( overlay.Picture, true ) ) : Vector3.One );
		material.SetFeature( "F_USE_TRANSLUCENT", 1 );
		return material;
	}

	// returns the front of a house or a window for a material that shows one, or null for any other
	private static Look FindOpening( BspMaterial source )
	{
		if ( source.Name.Contains( "window", StringComparison.OrdinalIgnoreCase ) && !source.Name.Contains( "glass", StringComparison.OrdinalIgnoreCase ) )
			return WINDOW;

		var number = source.Name.LastIndexOf( FACADE, StringComparison.OrdinalIgnoreCase ) + FACADE.Length;

		// lower ones are only the ledges between storeys
		if ( number < FACADE.Length || !char.IsDigit( source.Name.ElementAtOrDefault( number ) ) || source.Height < PICTURE_SIZE )
			return null;

		return FACADES[source.Name.Skip( number ).TakeWhile( char.IsDigit ).Sum( digit => digit - '0' ) % FACADES.Length];
	}

	// returns how often a picture repeats on a material to be as large as it should
	private static Vector2 GetTiles( Look look, BspMaterial source )
	{
		return look.IsPicture ? new Vector2( MathF.Max( 1, source.Width / look.Width ), MathF.Max( 1, source.Height / look.Height ) ) : Vector2.One;
	}

	private static Look MakePicture( string name, int width = PICTURE_SIZE )
	{
		return new Look( PICTURES + name, "", DULL, Packing: NormalPacking.Plain, Width: width, Height: PICTURE_SIZE );
	}

	private static Look MakePlant( string name, bool is_cut_out = false )
	{
		return new Look( PLANTS + name, "", DULL, Packing: NormalPacking.Plain, Width: PICTURE_SIZE, Height: PICTURE_SIZE, IsCutOut: is_cut_out );
	}

	// returns a material with the textures of one look, or two that blend, brought to an average colour
	private static Material Get( Look look, Look second, Vector3? average, Vector2? tiles = null )
	{
		var name = $"{look.Source}{look.Layer} {second?.Source}{second?.Layer} {tiles}";
		var key = (name, average is { } wanted ? (Color32?)new Color( wanted.x, wanted.y, wanted.z ) : null);

		if ( materials.TryGetValue( key, out var material ) )
			return material;

		var colour = FindTexture( look, "Color" );
		var tint = average is { } target ? Divide( target, GetAverage( colour ) ) : Vector3.One;

		materials[key] = material = SourceSurface.Create( $"stand-in {materials.Count}" );
		material.Set( "g_tColor", colour );
		material.Set( "g_tNormal", look.IsCutOut ? Texture.Load( FLAT ) : FindTexture( look, "Normal" ) );
		material.Set( "g_flNormalPacking", (float)look.Packing );
		material.Set( "g_vTint", tint );
		material.Set( "g_flRoughnessDull", look.Roughness );
		material.Set( "g_flRoughnessShiny", look.IsPicture && !look.IsCutOut ? GLOSSY : look.Roughness );
		material.Set( "g_flShineSource", look.IsPicture && !look.IsCutOut ? COLOUR_ALPHA : 0 );
		material.Set( "g_flMetalness", look.Metalness );
		material.Set( "g_vTiles", tiles ?? Vector2.One );

		if ( look.IsCutOut )
		{
			material.SetFeature( "F_USE_ALPHA_TEST", 1 );
			material.SetFeature( "F_RENDER_BACKFACES", 1 );
			material.Set( "g_flAlphaTestReference", LEAF_EDGE );
		}

		if ( second is null )
			return material;

		// the map only tells the first layer's colour, so the other keeps its own
		material.Set( "g_tColorB", FindTexture( second, "Color" ) );
		material.Set( "g_tNormalB", FindTexture( second, "Normal" ) );
		material.Set( "g_flNormalPackingB", (float)second.Packing );
		material.Set( "g_tBlendMask", Texture.White );
		material.Set( "g_vTintB", Divide( Vector3.One, tint ) );
		material.SetFeature( "F_USE_BLEND_LAYER", 1 );
		return material;
	}

	private static Texture FindTexture( Look look, string kind )
	{
		return look.Source.EndsWith( ".vmat" )
			? Material.Load( look.Source ).GetTexture( $"g_t{kind}{look.Layer}" )
			: Texture.Load( $"{look.Source}_{kind.ToLowerInvariant()}.{(look.IsPicture ? "png" : "vtex")}" );
	}

	// returns the average colour of a texture in linear light, of only what is not see through if asked
	private static Vector3 GetAverage( Texture texture, bool is_overlay = false )
	{
		if ( averages.TryGetValue( texture, out var average ) )
			return average;

		var mip = (int)MathF.Log2( MathF.Max( 1, MathF.Min( texture.Width, texture.Height ) / (float)SMALL ) );
		var pixels = texture.GetPixels( Math.Min( mip, texture.Mips - 1 ) );
		var sum = pixels.Aggregate( Vector3.Zero, ( sum, pixel ) => sum + ContentMaterials.ToLinear( new Vector3( pixel.r, pixel.g, pixel.b ) / 255f ) * (is_overlay ? pixel.a / 255f : 1) );
		return averages[texture] = sum / (is_overlay ? MathF.Max( 1, pixels.Sum( pixel => pixel.a / 255f ) ) : pixels.Length);
	}

	private static Vector3 Divide( Vector3 colour, Vector3 by )
	{
		return new Vector3( Divide( colour.x, by.x ), Divide( colour.y, by.y ), Divide( colour.z, by.z ) );
	}

	private static float Divide( float value, float by )
	{
		return by <= 0 ? 1 : MathF.Min( value / by, BRIGHTEST );
	}

	private static string FindClear( string name )
	{
		return CLEAR.FirstOrDefault( surface => name.Contains( surface.Word, StringComparison.OrdinalIgnoreCase ) ).Material;
	}

	private static Look Find( (string Word, Look Look)[] looks, string name )
	{
		return looks.FirstOrDefault( surface => name.Contains( surface.Word, StringComparison.OrdinalIgnoreCase ) ).Look;
	}
}
