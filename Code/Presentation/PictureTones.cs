using System;
using Sandbox.Rendering;

// shows light on the screen as source does, with a glow around what is bright, in place of the engine's own steps for these, which take far longer
public sealed class PictureTones
{
	private const int FIRST_SHRINK = 8;
	private const int LEAST_SIZE = 8;
	private const int MOST_SIZES = 5;

	// the steps of the glow's shader
	private const int TAKE = 0;
	private const int SHRINK = 1;
	private const int GROW = 2;

	// how many sizes of the engine's bloom the first one here stands for, and how strong that shows its glow
	private const int FIRST_SIZES = 3;
	private const float USUAL_STRENGTH = 0.5f;

	private readonly ComputeShader shader = new( "shaders/light_glow.shader" );
	private readonly Material material = Material.FromShader( "shaders/source_tones.shader" );
	private readonly CommandList commands = new( "tones" );
	private readonly List<Texture> sizes = new();
	private readonly CameraComponent camera;
	private readonly Bloom bloom;
	private readonly Tonemapping tonemapping;
	private (Vector2 Size, float Exposure, float Glow) made;

	// takes over from the camera's own effects, whose settings still count
	public PictureTones( CameraComponent camera )
	{
		this.camera = camera;
		bloom = camera.GetComponent<Bloom>();
		tonemapping = camera.GetComponent<Tonemapping>();
		bloom.Enabled = false;
		tonemapping.Enabled = false;
		camera.AddCommandList( commands, Stage.Tonemapping );
	}

	// changes what light is multiplied with, and how strong the glow is as a part of what is set up
	public void Show( float exposure, float strength )
	{
		camera.AutoExposure.Enabled = true;
		camera.AutoExposure.Compensation = 0;
		camera.AutoExposure.MinimumExposure = exposure;
		camera.AutoExposure.MaximumExposure = exposure;
		camera.AutoExposure.Rate = 0;

		var glow = ConsoleSystem.GetValue( "r_bloom" ).ToBool() ? bloom.Strength * strength * USUAL_STRENGTH : 0;

		if ( made == (Screen.Size, exposure, glow) )
			return;

		if ( made.Size != Screen.Size )
			Resize( Screen.Size );

		made = (Screen.Size, exposure, glow);
		material.Set( "GlowStrength", glow );
		commands.Reset();
		var picture = commands.Attributes.GrabFrameTexture( "ColorBuffer" );

		if ( glow > 0 )
			AddGlow( picture, exposure );

		commands.Blit( material );
	}

	// gives back what it holds and lets the camera's own effects show again
	public void Delete()
	{
		Clear();

		if ( !camera.IsValid() )
			return;

		camera.RemoveCommandList( commands );
		bloom.Enabled = true;
		tonemapping.Enabled = true;
	}

	private void Clear()
	{
		foreach ( var size in sizes )
		{
			size.Dispose();
		}

		sizes.Clear();
	}

	private void Resize( Vector2 screen )
	{
		Clear();
		var (width, height) = ((int)screen.x / FIRST_SHRINK, (int)screen.y / FIRST_SHRINK);

		do
		{
			sizes.Add( Texture.CreateRenderTarget().WithSize( Math.Max( width, 1 ), Math.Max( height, 1 ) ).WithFormat( ImageFormat.RGBA16161616F ).WithUAVBinding().Create( "glow" ) );
			(width, height) = (width / 2, height / 2);
		}
		while ( sizes.Count < MOST_SIZES && Math.Min( width, height ) >= LEAST_SIZE );

		material.Set( "Glow", sizes[0] );
	}

	// takes what is bright from the picture, makes it smaller and smaller, and puts all sizes together
	private void AddGlow( RenderTargetHandle picture, float exposure )
	{
		commands.Attributes.Set( "Source", picture.ColorTexture );
		commands.Attributes.Set( "Exposure", exposure );
		commands.Attributes.Set( "Threshold", bloom.Threshold );
		commands.Attributes.Set( "Knee", bloom.Threshold * bloom.SoftKnee );
		Dispatch( TAKE, sizes[0] );

		for ( var i = 1; i < sizes.Count; i++ )
		{
			commands.Attributes.Set( "Source", sizes[i - 1] );
			Dispatch( SHRINK, sizes[i] );
		}

		for ( var i = sizes.Count - 2; i >= 0; i-- )
		{
			commands.Attributes.Set( "Source", sizes[i + 1] );
			commands.Attributes.Set( "Share", i == 0 ? MathF.Pow( bloom.Scatter, FIRST_SIZES ) : bloom.Scatter );
			Dispatch( GROW, sizes[i] );
		}
	}

	// fills one of the sizes from what is set as the source, after which it can be read
	private void Dispatch( int step, Texture result )
	{
		commands.ResourceBarrierTransition( result, ResourceState.UnorderedAccess );
		commands.Attributes.Set( "Step", step );
		commands.Attributes.Set( "Result", result );
		commands.DispatchCompute( shader, result.Width, result.Height, 1 );
		commands.ResourceBarrierTransition( result, ResourceState.PixelShaderResource | ResourceState.NonPixelShaderResource );
	}
}
