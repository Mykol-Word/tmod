using Sandbox.Rendering;

// hides what a camera would see behind a map's sky, since maps have rooms there
public sealed class SkyOpenings : BasePostProcess<SkyOpenings>
{
	public const string SHADER = "shaders/sky_opening.shader";
	private const string STEP = "D_STEP";

	// what the shader does before solid things are drawn, and after
	private const int HIDE = 2;
	private const int MARK = 1;
	private const int OPEN = 0;

	private readonly CommandList before = new( "hide behind sky" );
	private readonly CommandList after = new( "open sky" );

	// the sides of the map through which its sky is seen
	public Model Sides { get; set; }

	public override void Render()
	{
		before.Reset();
		after.Reset();
		Draw( before, HIDE );
		Draw( after, MARK );
		after.Blit( Sides.Materials[0], MakeSettings( OPEN ) );
		InsertCommandList( before, Stage.AfterDepthPrepass, 0, "hide behind sky" );
		InsertCommandList( after, Stage.AfterOpaque, 0, "open sky" );
	}

	private void Draw( CommandList list, int step )
	{
		list.DrawModel( Sides, global::Transform.Zero, MakeSettings( step ) );
	}

	private static RenderAttributes MakeSettings( int step )
	{
		var settings = new RenderAttributes();
		settings.SetCombo( STEP, step );
		return settings;
	}
}
