using System;

// makes the lines that beams and ropes are drawn with
public static class Lines
{
	private const string MATERIAL = "materials/default/default_line.vmat";

	// rough, not metal and open to light
	private static readonly Lazy<Texture> dull = new( () => Texture.Create( 1, 1 ).WithData( new byte[] { 200, 0, 255, 255 } ).Finish() );

	// materials with a picture, kept for good since the engine reuses the names of freed ones
	private static readonly Dictionary<Texture, Material> pictures = new();

	// covers a line with a picture that repeats along it, which glows if it only adds light
	public static void SetPicture( LineRenderer line, Texture picture, float length, bool is_additive )
	{
		if ( !pictures.TryGetValue( picture, out var material ) )
		{
			pictures[picture] = material = Material.Load( MATERIAL ).CreateCopy();
			material.Set( "g_tColor", picture );
			material.Set( "g_tRma", dull.Value );
		}

		line.Texturing = line.Texturing with { Material = material, WorldSpace = true, UnitsPerTexture = length };
		line.Additive = is_additive;
		line.Opaque = false;
		line.Lighting = !is_additive;
		line.CastShadows = !is_additive;
	}

	// adds a line drawn through a list of points
	public static LineRenderer Create( Component owner )
	{
		var line = owner.AddComponent<LineRenderer>();
		line.UseVectorPoints = true;
		line.VectorPoints = new List<Vector3>();

		// without a material each line frees a copy, whose name the engine then gives to the next material it loads
		line.Texturing = line.Texturing with { Material = Material.Load( MATERIAL ) };
		return line;
	}
}
