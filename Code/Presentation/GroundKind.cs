using System;

// what something is made of, as heard in steps and seen in bullet holes
public sealed record GroundKind( string Word, string Step, string SurfaceName )
{
	private const int STEP_SOUNDS = 4;

	// the first word found decides, so the more telling ones come first
	private static readonly GroundKind[] KINDS =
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
		new( "carpet", "dirt", "fabric" ),
		new( "wood", "wood", "wood" ),
		new( "crate", "wood", "wood" ),
		new( "metal", "metal", "metal" ),
		new( "steel", "metal", "metal" ),
		new( "vent", "duct", "metal" ),
		new( "tile", "tile", "ceramic" ),
		new( "plastic", "tile", "plastic" ),
		new( "flesh", "dirt", "flesh" ),
		new( "", "concrete", "default" )
	};

	public static GroundKind[] All => KINDS;

	// returns what a material is made of, from what its file says or else its name
	public static GroundKind For( string material, ContentFiles files )
	{
		var given = VmtFile.Load( material, files )?.Get( "$surfaceprop" );
		return Find( string.IsNullOrEmpty( given ) ? material : given );
	}

	// returns the kind a surface in the scene was made with
	public static GroundKind For( Surface surface )
	{
		return Array.Find( KINDS, kind => kind.SurfaceName == surface?.ResourceName ) ?? KINDS[^1];
	}

	// returns the path of one of gmod's footstep sounds
	public string GetStepSound( Random random )
	{
		return $"player/footsteps/{Step}{random.Next( STEP_SOUNDS ) + 1}.wav";
	}

	private static GroundKind Find( string name )
	{
		return Array.Find( KINDS, kind => name.Contains( kind.Word, StringComparison.OrdinalIgnoreCase ) );
	}
}
