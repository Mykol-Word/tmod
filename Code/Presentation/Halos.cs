using Sandbox.Rendering;

// draws every halo as gmod does, from the shape of its objects, so that detailed models cost no more than plain ones
public sealed class Halos : BasePostProcess<Halos>
{
	private const int ORDER = 1000;
	private const float SCREEN_HEIGHT = 1080f;

	private static readonly Material SHAPE = Material.FromShader( "shaders/halo_shape.shader" );
	private static readonly Material GLOW = Material.FromShader( "shaders/halo.shader" );

	private readonly CommandList drawing = new( "halos" );

	public override void Render()
	{
		var halos = Scene.GetAllComponents<Halo>().Where( halo => halo.Targets.Count > 0 ).ToList();

		if ( halos.Count == 0 )
			return;

		drawing.Reset();
		var shape = drawing.GetRenderTarget( "halo shape", 1, ImageFormat.RGBA16161616F, ImageFormat.D24S8 );

		// what looks the same shares a glow, as in gmod
		foreach ( var alike in halos.GroupBy( halo => (halo.Colour, halo.HiddenColour, halo.Width) ) )
			Draw( shape, alike.SelectMany( halo => halo.Targets ), alike.Key.Colour, alike.Key.HiddenColour, alike.Key.Width );

		InsertCommandList( drawing, Stage.AfterTransparent, ORDER, "halos" );
	}

	private void Draw( RenderTargetHandle shape, IEnumerable<Renderer> targets, Color colour, Color hidden_colour, float width )
	{
		drawing.SetRenderTarget( shape );
		drawing.Clear( Color.Transparent );

		// one may have been removed since it was asked for
		foreach ( var target in targets.Where( target => target.IsValid() ) )
			drawing.DrawRenderer( target, new RendererSetup { Material = SHAPE } );

		drawing.ClearRenderTarget();

		var reach = width / SCREEN_HEIGHT;
		var screen = Camera.ScreenRect.Size;
		drawing.Attributes.Set( "Shape", shape.ColorTexture );
		drawing.Attributes.Set( "Seen", colour );
		drawing.Attributes.Set( "Hidden", hidden_colour );
		drawing.Attributes.Set( "Reach", new Vector2( reach * screen.y / screen.x, reach ) );
		drawing.Blit( GLOW );
	}
}
