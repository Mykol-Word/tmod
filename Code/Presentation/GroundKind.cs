using System;

// what something is made of by a word in its name: what gmod calls that, and the surface here that is most like it
public sealed record GroundKind( string Word, string GmodName, string SurfaceName )
{
	private const string PROPERTY = "$surfaceprop";

	// the first word found decides, so the more telling ones come first
	private static readonly GroundKind[] ALL =
	{
		new( "glass", "glass", "glass" ),
		new( "window", "glass", "glass" ),
		new( "grate", "metalgrate", "metal" ),
		new( "chainlink", "chainlink", "metal" ),
		new( "grass", "grass", "grass" ),
		new( "gravel", "gravel", "dirt" ),
		new( "sand", "sand", "dirt" ),
		new( "mud", "mud", "dirt" ),
		new( "snow", "snow", "dirt" ),
		new( "dirt", "dirt", "dirt" ),
		new( "nature", "dirt", "dirt" ),
		new( "carpet", "carpet", "fabric" ),
		new( "wood", "wood", "wood" ),
		new( "crate", "wood_crate", "wood" ),
		new( "metal", "metal", "metal" ),
		new( "steel", "metal", "metal" ),
		new( "vent", "metalvent", "metal" ),
		new( "tile", "tile", "ceramic" ),
		new( "plastic", "plastic", "plastic" ),
		new( "flesh", "flesh", "flesh" ),
		new( "", "concrete", "default" )
	};

	public static GroundKind[] All => ALL;

	// returns what gmod calls what a material is made of, from what its file says if that is known or else its name
	public static string GetGmodName( string material, ContentFiles files, Surfaces surfaces )
	{
		return surfaces.Find( VmtFile.Load( material, files )?.Get( PROPERTY ) ?? "" )?.Name ?? For( material, files ).GmodName;
	}

	// returns what a material is made of, from what its file says or else its name
	public static GroundKind For( string material, ContentFiles files )
	{
		var given = VmtFile.Load( material, files )?.Get( PROPERTY );
		return Find( string.IsNullOrEmpty( given ) ? material : given );
	}

	// returns what a name sounds like it is made of
	public static GroundKind Find( string name )
	{
		return Array.Find( ALL, kind => name.Contains( kind.Word, StringComparison.OrdinalIgnoreCase ) );
	}
}
