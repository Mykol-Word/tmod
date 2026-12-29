using Sandbox.Rendering;

// brightens dark places and dims bright ones as far as the map wants, like gmod's own high dynamic range
public sealed class EyeAdaptation : Component
{
	private const float LEAST = 0.5f;
	private const float MOST = 2f;
	private const float STEADY = 1f;

	// scripts and maps give the bloom for gmod's screen, where 1 is what the scene is set up with
	private const float USUAL_BLOOM = 1f;

	// before the exposure is applied
	private const int COUNT_ORDER = -1;

	// how often the picture is looked at, in seconds, at how many points, and how much of it
	private const float INTERVAL = 0.1f;
	private static readonly Vector2 POINTS = new( 256, 144 );
	private static readonly Vector2 MIDDLE = new( 0.9f, 0.85f );

	private readonly CommandList counting = new( "count brightness" );
	private ComputeShader counter;
	private GpuBuffer<uint> counts;
	private bool is_counted;
	private bool is_reading;
	private uint[] seen;
	private TimeSince last_count;

	// what light is multiplied with, or 0 before the picture was looked at
	private float exposure;
	private float scene_bloom;

	public WorldView World { get; set; }

	protected override void OnStart()
	{
		Scene.Camera.GetComponent<Tonemapping>().CurveMaterial = Material.FromShader( "shaders/source_tones.shader" );
		scene_bloom = Scene.Camera.GetComponent<Bloom>().Strength;
		counter = new ComputeShader( "shaders/brightness_count.shader" );
		counts = new GpuBuffer<uint>( SourceExposure.STEPS );
		Scene.Camera.AddCommandList( counting, Stage.Tonemapping, COUNT_ORDER );
	}

	protected override void OnDestroy()
	{
		counts.Dispose();

		if ( !Scene.Camera.IsValid() )
			return;

		Scene.Camera.RemoveCommandList( counting );
		Show( STEADY, USUAL_BLOOM );
	}

	protected override void OnUpdate()
	{
		// source shows other maps just as they are
		if ( !World.Map.HasHdrLight )
		{
			Show( STEADY, USUAL_BLOOM );
			return;
		}

		var control = World.Client.Entities.FindHandle( World.Client.Player.GetInt( "m_hTonemapController" ) );
		var least = Read( control, "AutoExposureMin", LEAST );
		var most = System.MathF.Max( least, Read( control, "AutoExposureMax", MOST ) );

		if ( seen is not null )
		{
			var target = SourceExposure.FindTarget( seen, exposure > 0 ? exposure : STEADY, least, most );
			exposure = exposure > 0 ? SourceExposure.Approach( exposure, target, Time.Delta ) : target;
		}

		Show( exposure > 0 ? exposure : System.Math.Clamp( STEADY, least, most ), Read( control, "BloomScale", USUAL_BLOOM ) );
	}

	// has the picture looked at from time to time, and takes what was seen in it a little later
	// this is done late, as the engine first finishes drawing the last frame
	protected override void OnPreRender()
	{
		counting.Reset();

		if ( !World.Map.HasHdrLight )
			return;

		if ( is_counted && !is_reading )
		{
			is_reading = true;
			counts.GetDataAsync( data =>
			{
				seen = data.ToArray();
				is_counted = is_reading = false;
			} );
		}

		if ( is_counted || last_count < INTERVAL )
			return;

		last_count = 0;
		is_counted = true;
		counting.Clear( counts, 0 );
		counting.UavBarrier( counts );
		counting.Attributes.GrabFrameTexture( "ColorBuffer" );
		counting.Attributes.Set( "Counts", counts );
		counting.Attributes.Set( "Points", POINTS );
		counting.Attributes.Set( "Middle", MIDDLE );
		counting.Attributes.Set( "Darkest", SourceExposure.DARKEST );
		counting.Attributes.Set( "StepsPerDoubling", SourceExposure.STEPS_PER_DOUBLING );
		counting.Attributes.Set( "Steps", SourceExposure.STEPS );
		counting.DispatchCompute( counter, (int)POINTS.x, (int)POINTS.y, 1 );
	}

	private void Show( float shown, float bloom )
	{
		var tones = Scene.Camera.GetComponent<Tonemapping>();
		tones.MinimumExposure = shown;
		tones.MaximumExposure = shown;
		tones.Rate = 0;
		Scene.Camera.GetComponent<Bloom>().Strength = scene_bloom * bloom;
	}

	// returns a setting of the map's, or the usual value if it leaves it alone
	private static float Read( Entity control, string name, float usual )
	{
		return control is null || control.GetInt( $"m_bUseCustom{name}" ) == 0 ? usual : control.GetFloat( $"m_flCustom{name}" );
	}
}
