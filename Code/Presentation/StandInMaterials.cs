using System;

// picks shipped surfaces to show in place of materials whose files are not here
public static class StandInMaterials
{
	private const string PLAIN = "materials/default/white.vmat";
	private const string STEEL = "materials/construction/steel/steel.vmat";

	// the first word found in a material's name decides, so the more telling ones come first
	private static readonly (string Word, string Material)[] SURFACES =
	{
		("glass", "materials/sbox/glass/glass_a.vmat"),
		("window", "materials/sbox/glass/glass_a.vmat"),
		("water", "materials/water/water_clear.vmat"),
		("brick", "materials/sbox/wall/wall_brick_b_trim_noalpha.vmat"),
		("ceiling", "materials/sbox/ceiling/ceiling_tiles_a.vmat"),
		("tilefloor", "materials/sbox/floor/tile_b.vmat"),
		("tile", "materials/sbox/wall/tile_a.vmat"),
		("woodfloor", "materials/sbox/floor/wooden_flooring_b.vmat"),
		("crate", "materials/sbox/floor/wooden_flooring_a.vmat"),
		("wood", "materials/sbox/floor/wooden_flooring_a.vmat"),
		("plywood", "materials/sbox/floor/wooden_flooring_a.vmat"),
		("roof", "materials/sbox/roof/roof_bitumen_panels.vmat"),
		("plaster", "materials/sbox/wall/plaster_c.vmat"),
		("wallpaper", "materials/sbox/wall/wallpaper_a.vmat"),
		("cinder", "materials/sbox/wall/block_b.vmat"),
		("block", "materials/sbox/wall/block_a.vmat"),
		("concretefloor", "materials/sbox/wall/concrete_painted_b.vmat"),
		("concretewall", "materials/sbox/wall/concrete_painted_a.vmat"),
		("concrete", "materials/sbox/wall/concrete_rough_a.vmat"),
		("stone", "materials/sbox/wall/concrete_rough_a.vmat"),
		("rock", "materials/sbox/wall/concrete_rough_a.vmat"),
		("cliff", "materials/sbox/wall/concrete_rough_a.vmat"),
		("building", "materials/sbox/wall/wall_brick_b_trim_noalpha.vmat"),
		("project_", "materials/sbox/wall/wall_brick_b_trim_noalpha.vmat"),
		("row_", "materials/sbox/wall/wall_brick_b_trim_noalpha.vmat"),
		("hunter/", "materials/construction/tiles/generic_tiles.vmat"),
		("plastic", "materials/construction/tiles/generic_tiles.vmat"),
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
		("rail", STEEL)
	};

	// tinted copies are kept for good, since the engine gives the name of a freed copy to the next material it loads
	private static readonly Dictionary<(string, Color32), Material> materials = new();

	// returns a surface that suits a material's name
	public static Material For( string name )
	{
		return Material.Load( FindSurface( name ) ?? PLAIN );
	}

	// returns a surface of one colour
	public static Material Plain( Color colour )
	{
		return Tint( PLAIN, colour );
	}

	// returns a surface that suits a material's name, tinted towards the average colour the map gives for it
	public static Material For( string name, Color average )
	{
		var surface = FindSurface( name ) ?? PLAIN;
		return Tint( surface, surface == PLAIN ? average : Brighten( average ) );
	}

	private static Material Tint( string surface, Color tint )
	{
		var key = (surface, (Color32)tint);

		if ( !materials.TryGetValue( key, out var material ) )
		{
			materials[key] = material = Material.Load( surface ).CreateCopy();
			material.Set( "g_vColorTint", tint );
		}

		return material;
	}

	private static string FindSurface( string name )
	{
		return SURFACES.FirstOrDefault( surface => name.Contains( surface.Word, StringComparison.OrdinalIgnoreCase ) ).Material;
	}

	// keeps a colour's hue but not how dark it is, which the surface's own texture already shows
	private static Color Brighten( Color color )
	{
		var most = MathF.Max( color.r, MathF.Max( color.g, color.b ) );
		return most <= 0 ? Color.White : new Color( color.r / most, color.g / most, color.b / most );
	}
}
