// makes materials that look like those of the source engine
public static class SourceSurface
{
	// the texture of the directions of something even
	public const string FLAT = "materials/default/default_normal.tga";

	private const string SHADER = "shaders/source_surface.shader";

	// the engine lights only what asks for it by the light of the place it is at
	private const string LIT_BY_PLACE = "NeedsLightProbe";

	// returns a new material without any textures
	public static Material Create( string name )
	{
		var material = Material.Create( name, SHADER );
		LightByPlace( material );
		return material;
	}

	// makes what has a material be lit like the room it is in
	public static void LightByPlace( Material material )
	{
		material.Attributes.Set( LIT_BY_PLACE, true );
	}
}
