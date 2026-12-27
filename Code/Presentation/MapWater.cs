// fills a map's pools and lakes with water that has depth
public static class MapWater
{
	private const string USUAL = "materials/water/green.water.vmat";

	// what water of an unknown kind looks like
	private static readonly WaterLook UNKNOWN = new( null, 0, 384 );

	// source counts how far one looks through water and the engine how deep it is, which is this much of it at the usual slant
	private const float SLANT = 0.4f;

	// how fast the colour of the depths takes over from the edge, where 1 is evenly
	private const float DEPTH_CURVE = 0.75f;

	// source's water is calm, with slow and wide ripples that hardly bend what is seen through it and no light playing on the ground
	private const float RIPPLES = 0.17f;
	private const float RIPPLE_SIZE = 500;
	private const float BENDING = 0.5f;
	private const float CAUSTICS = 0;

	// ripples are too small to see from afar, where they only blur what the water mirrors instead of glittering
	private const float NEAR_ROUGHNESS = 0.06f;
	private const float FAR_ROUGHNESS = 0.7f;

	// seen at such a slant, water mostly shows the sky
	private const float FAR_MIRROR = 0.35f;

	// how far away water is clear in maps that do not say
	public const float USUAL_REACH = 2000;

	// returns what water of a colour looks like in the distance
	public static Material MakeFar( Color colour )
	{
		var material = SourceSurface.Create( "far water" );
		material.Set( "g_tColor", Texture.White );
		material.Set( "g_tNormal", Texture.Load( SourceSurface.FLAT ) );
		material.Set( "g_vTint", Vector3.Lerp( (Vector3)colour, Vector3.One, FAR_MIRROR ) );
		material.Set( "g_flRoughnessDull", FAR_ROUGHNESS );
		material.Set( "g_flRoughnessShiny", FAR_ROUGHNESS );
		return material;
	}

	// adds the water of a map in the colour its own water has, if that is known
	public static void Add( GameObject target, IEnumerable<ConvexShape> pools, WaterLook look, WaterLook beneath, WaterDetail detail )
	{
		var material = Material.Load( USUAL ).CreateCopy();
		var (colour, start, end) = look ?? beneath ?? UNKNOWN;
		var inside = beneath ?? look ?? UNKNOWN;
		material.Set( "WaterFogDepthRange", new Vector2( start, end ) * SLANT );

		// source's water is clear at its edge and only gets its colour with how deep it is
		material.Set( "WaterFogDepthCurve", DEPTH_CURVE );
		material.Set( "Opacity", 0f );
		material.Set( "DetailStrength", RIPPLES );
		material.Set( "DetailScale", RIPPLE_SIZE );
		material.Set( "RefractionStrength", BENDING );
		material.Set( "CausticsIntensity", CAUSTICS );
		material.Set( "g_fRoughness", NEAR_ROUGHNESS );

		if ( colour is { } fog )
		{
			material.Set( "WaterFogColor", (Vector3)fog );
			material.Set( "SurfaceColor", (Vector3)fog );
			material.Set( "UndersideColor", (Vector3)(inside.Colour ?? fog) );
		}

		SourceSurface.LightByPlace( material );
		detail.Clear = material;
		detail.Plain = material.CreateCopy();
		SourceSurface.LightByPlace( detail.Plain );
		detail.Plain.Set( "Opacity", 1f );
		detail.Plain.Set( "UndersideOpacity", 1f );
		detail.Plain.Set( "g_fRoughness", FAR_ROUGHNESS );

		foreach ( var pool in pools )
		{
			var water = new GameObject( target, false, "water" );
			water.WorldPosition = new Vector3( (pool.Low.X + pool.High.X) / 2, (pool.Low.Y + pool.High.Y) / 2, pool.High.Z );

			var body = water.AddComponent<WaterBody>();
			body.Size = new Vector2( pool.High.X - pool.Low.X, pool.High.Y - pool.Low.Y );
			body.Depth = pool.High.Z - pool.Low.Z;
			body.ReflectionEnvironment = WaterBody.EnvironmentMode.SceneProbes;
			body.OverrideUnderwaterFogColor = inside.Colour is not null;
			body.UnderwaterFogColor = inside.Colour ?? Color.White;
			body.UnderwaterFogAttenuationDistance = inside.End;
			body.UnderwaterColorGrade = 0;
			body.UnderwaterVignette = 0;
			body.UnderwaterBlur = 0.1f;
			body.UnderwaterParticleDensity = 0;
			water.Enabled = true;
			detail.Add( body, pool );
		}
	}
}

// the colour of the depths of water in linear light, if that is known, and how deep one sees before they start and before there is nothing else
public sealed record WaterLook( Color? Colour, float Start, float End );
