// brightens dark places and dims bright ones as far as the map wants, like gmod's own high dynamic range
public sealed class EyeAdaptation : Component
{
	private const float LEAST = 0.5f;
	private const float MOST = 2f;
	private const float STEADY = 1f;

	// scripts and maps give the bloom for gmod's screen, where 1 is what the scene is set up with
	private const float USUAL_BLOOM = 1f;

	private float scene_bloom;

	public WorldView World { get; set; }

	protected override void OnStart()
	{
		Scene.Camera.GetComponent<Tonemapping>().CurveMaterial = Material.FromShader( "shaders/source_tones.shader" );
		scene_bloom = Scene.Camera.GetComponent<Bloom>().Strength;
	}

	protected override void OnDestroy()
	{
		if ( Scene.Camera.IsValid() )
			Show( LEAST, MOST, USUAL_BLOOM );
	}

	protected override void OnUpdate()
	{
		// source shows other maps just as they are
		if ( !World.Map.HasHdrLight )
		{
			Show( STEADY, STEADY, USUAL_BLOOM );
			return;
		}

		var control = World.Client.Entities.FindHandle( World.Client.Player.GetInt( "m_hTonemapController" ) );
		Show( Read( control, "AutoExposureMin", LEAST ), Read( control, "AutoExposureMax", MOST ), Read( control, "BloomScale", USUAL_BLOOM ) );
	}

	private void Show( float least, float most, float bloom )
	{
		var tones = Scene.Camera.GetComponent<Tonemapping>();
		tones.MinimumExposure = least;
		tones.MaximumExposure = System.MathF.Max( least, most );
		Scene.Camera.GetComponent<Bloom>().Strength = scene_bloom * bloom;
	}

	// returns a setting of the map's, or the usual value if it leaves it alone
	private static float Read( Entity control, string name, float usual )
	{
		return control is null || control.GetInt( $"m_bUseCustom{name}" ) == 0 ? usual : control.GetFloat( $"m_flCustom{name}" );
	}
}
