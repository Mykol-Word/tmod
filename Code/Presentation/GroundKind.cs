using System;

// what something is made of, as heard in steps and seen in bullet holes, with the letter gmod knows it by
public sealed record GroundKind( string Word, string Step, string SurfaceName, char Letter )
{
	private const int STEP_SOUNDS = 4;

	// the first word found decides, so the more telling ones come first
	private static readonly GroundKind[] KINDS =
	{
		new( "glass", "glass", "glass", 'Y' ),
		new( "window", "glass", "glass", 'Y' ),
		new( "grate", "metalgrate", "metal", 'G' ),
		new( "chainlink", "chainlink", "metal", 'G' ),
		new( "grass", "grass", "grass", 'U' ),
		new( "gravel", "gravel", "dirt", 'D' ),
		new( "sand", "sand", "dirt", 'N' ),
		new( "mud", "mud", "dirt", 'D' ),
		new( "snow", "snow", "dirt", 'J' ),
		new( "dirt", "dirt", "dirt", 'D' ),
		new( "nature", "dirt", "dirt", 'D' ),
		new( "carpet", "dirt", "fabric", 'C' ),
		new( "wood", "wood", "wood", 'W' ),
		new( "crate", "wood", "wood", 'W' ),
		new( "metal", "metal", "metal", 'M' ),
		new( "steel", "metal", "metal", 'M' ),
		new( "vent", "duct", "metal", 'V' ),
		new( "tile", "tile", "ceramic", 'T' ),
		new( "plastic", "tile", "plastic", 'L' ),
		new( "flesh", "dirt", "flesh", 'F' ),
		new( "", "concrete", "default", 'C' )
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

	// returns what a name sounds like it is made of
	public static GroundKind Find( string name )
	{
		return Array.Find( KINDS, kind => name.Contains( kind.Word, StringComparison.OrdinalIgnoreCase ) );
	}
}
