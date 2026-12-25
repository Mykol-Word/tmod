using Sandbox.Rendering;

// changes the picture of the world the way lua asks for, before anything is written over it
public sealed class ScreenPasses : BasePostProcess<ScreenPasses>
{
	private const int ORDER = 4500;

	private static readonly Material CHANGE = Material.FromShader( "shaders/screen_pass.shader" );
	private static readonly Material REMEMBER = Material.FromShader( "shaders/screen_memory.shader" );

	private readonly CommandList remembering = new( "lua memory" );
	private Texture memory;

	// what lua draws with, and what it asked for in this frame
	public LuaImages Images { get; set; }
	public PaintList List { get; set; }

	public override void Render()
	{
		for ( var i = 0; i < List.Passes.Count; i++ )
		{
			var pass = List.Passes[i];

			if ( pass.Kind == ScreenPassKind.Memory )
				Remember( pass.Remembered, ORDER + i * 2 );

			var settings = new RenderAttributes();
			settings.Set( "Kind", (int)pass.Kind );
			settings.Set( "Amount", pass.Strength );
			settings.Set( "Threshold", pass.Threshold );
			settings.Set( "Size", new Vector2( pass.Size.X, pass.Size.Y ) );
			settings.Set( "Place", new Vector2( pass.Place.X, pass.Place.Y ) );
			settings.Set( "Tint", (Vector3)pass.Colour );
			settings.Set( "Vividness", pass.Saturation );
			settings.Set( "Image", pass.Kind == ScreenPassKind.Memory ? memory : Images.Find( pass.Image ) ?? Texture.White );
			Blit( new BlitMode { Material = CHANGE, Attributes = settings, RenderStage = Stage.AfterPostProcess, Order = ORDER + i * 2 + 1, WantsBackbuffer = true }, $"lua {pass.Kind}" );
		}
	}

	protected override void OnDestroy()
	{
		memory?.Dispose();
	}

	// mixes some of the picture so far into what is remembered
	private void Remember( float share, int order )
	{
		if ( memory?.Size != Screen.Size )
		{
			memory?.Dispose();
			memory = Texture.CreateRenderTarget().WithSize( Screen.Size ).WithFormat( ImageFormat.RGBA16161616F ).Create();
			share = 1;
		}

		if ( share == 0 )
			return;

		remembering.Reset();
		remembering.Attributes.GrabFrameTexture( "ColorBuffer" );
		remembering.Attributes.Set( "Share", share );
		remembering.SetRenderTarget( RenderTarget.From( memory ) );
		remembering.Blit( REMEMBER );
		remembering.ClearRenderTarget();
		InsertCommandList( remembering, Stage.AfterPostProcess, order, "lua memory" );
	}
}
