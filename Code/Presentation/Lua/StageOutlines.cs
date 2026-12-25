// the glowing lines lua puts around models
public sealed class StageOutlines
{
	// how wide the glow is for a pixel of blur
	private const float WIDTH = 0.14f;

	private static readonly Material GLOW = Material.FromShader( "shaders/halo.shader" );

	private readonly GameObject root;
	private readonly List<HighlightOutline> outlines = new();
	private int used;

	public StageOutlines( GameObject root )
	{
		this.root = root;
	}

	// forgets the last frame
	public void Reset()
	{
		used = 0;
	}

	// puts a line around everything an object shows
	public void Add( GameObject target, Color colour, float width, bool ignores_depth )
	{
		if ( used == outlines.Count )
			outlines.Add( ObjectHighlight.Create( new GameObject( root, true, "outline" ) ) );

		var outline = outlines[used++];
		outline.Show( target, new HighlightStyle( colour, ignores_depth ? colour : Color.Transparent, width * WIDTH ) );
		outline.Material = GLOW;
	}

	// hides the lines that were not asked for in this frame
	public void Finish()
	{
		foreach ( var outline in outlines.Skip( used ) )
		{
			outline.Hide();
		}
	}
}
