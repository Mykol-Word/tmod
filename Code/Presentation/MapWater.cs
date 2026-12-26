// fills a map's pools and lakes with water that has depth
public static class MapWater
{
	private const string USUAL = "materials/water/green.water.vmat";

	// what water of an unknown kind looks like
	private static readonly WaterLook UNKNOWN = new( null, 0, 384 );

	// source counts how far one looks through water and the engine how deep it is, which is this much of it at the usual slant
	private const float SLANT = 0.5f;

	// how far away water is clear in maps that do not say
	public const float USUAL_REACH = 2000;

	// adds the water of a map in the colour its own water has, if that is known
	public static void Add( GameObject target, IEnumerable<ConvexShape> pools, WaterLook look, WaterDetail detail )
	{
		var material = Material.Load( USUAL ).CreateCopy();
		var (colour, start, end) = look ?? UNKNOWN;
		material.Set( "WaterFogDepthRange", new Vector2( start, end ) * SLANT );

		// source's water is clear at its edge and only gets its colour with how deep it is
		material.Set( "WaterFogDepthCurve", 1f );
		material.Set( "Opacity", 0f );

		if ( colour is { } fog )
		{
			material.Set( "WaterFogColor", (Vector3)fog );
			material.Set( "SurfaceColor", (Vector3)fog );
			material.Set( "UndersideColor", (Vector3)fog );
		}

		SourceSurface.LightByPlace( material );
		detail.Clear = material;
		detail.Plain = material.CreateCopy();
		SourceSurface.LightByPlace( detail.Plain );
		detail.Plain.Set( "Opacity", 1f );
		detail.Plain.Set( "UndersideOpacity", 1f );

		foreach ( var pool in pools )
		{
			var water = new GameObject( target, false, "water" );
			water.WorldPosition = new Vector3( (pool.Low.X + pool.High.X) / 2, (pool.Low.Y + pool.High.Y) / 2, pool.High.Z );

			var body = water.AddComponent<WaterBody>();
			body.Size = new Vector2( pool.High.X - pool.Low.X, pool.High.Y - pool.Low.Y );
			body.Depth = pool.High.Z - pool.Low.Z;
			body.ReflectionEnvironment = WaterBody.EnvironmentMode.SceneProbes;
			body.OverrideUnderwaterFogColor = colour is not null;
			body.UnderwaterFogColor = colour ?? Color.White;
			body.UnderwaterFogAttenuationDistance = end;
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
