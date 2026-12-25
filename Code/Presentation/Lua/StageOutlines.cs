// the glowing lines lua puts around models
public sealed class StageOutlines
{
	// how wide the engine's lines are for each pixel gmod blurs its by
	private const float WIDTH = 0.12f;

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

		outlines[used++].Show( target, new HighlightStyle( colour, ignores_depth ? colour : Color.Transparent, width * WIDTH ) );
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
