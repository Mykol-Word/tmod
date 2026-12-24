// makes the lines that beams and ropes are drawn with
public static class Lines
{
	private const string MATERIAL = "materials/default/default_line.vmat";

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
