using Sandbox.Rendering;

// makes the picture a camera takes opaque, since fine hair would leave holes in it
public sealed class SolidPicture : BasePostProcess<SolidPicture>
{
	private const int ORDER = 4500;

	private static readonly Material COPY = Material.FromShader( "shaders/screen_memory.shader" );

	public override void Render()
	{
		var settings = new RenderAttributes();
		settings.Set( "Share", 1f );
		Blit( new BlitMode { Material = COPY, Attributes = settings, RenderStage = Stage.AfterPostProcess, Order = ORDER, WantsBackbuffer = true }, "solid picture" );
	}
}
