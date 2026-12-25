// fills a map's pools and lakes with water that has depth
public static class MapWater
{
	private const string USUAL = "materials/water/green.water.vmat";

	// how deep water of an unknown kind can be seen into
	private const float USUAL_DEPTH = 384;

	// how far away water is clear in maps that do not say
	public const float USUAL_REACH = 2000;

	// adds the water of a map in the colour its own water has, if that is known
	public static void Add( GameObject target, IEnumerable<ConvexShape> pools, VmtFile look, WaterDetail detail )
	{
		var material = Material.Load( USUAL ).CreateCopy();
		var depth = look?.GetNumber( "$fogend", USUAL_DEPTH ) ?? USUAL_DEPTH;
		material.Set( "WaterFogDepthRange", new Vector2( look?.GetNumber( "$fogstart", 0 ) ?? 0, depth ) );
		var colour = ReadColour( look );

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
			body.UnderwaterFogAttenuationDistance = depth;
			body.UnderwaterColorGrade = 0;
			body.UnderwaterVignette = 0;
			body.UnderwaterBlur = 0.1f;
			body.UnderwaterParticleDensity = 0;
			water.Enabled = true;
			detail.Add( body, pool );
		}
	}

	// returns the colour of a water material's depths in linear light, or null if it does not say
	private static Color? ReadColour( VmtFile look )
	{
		if ( look?.GetNumbers( "$fogcolor" ) is not { Length: 3 } numbers )
			return null;

		var colour = ContentMaterials.ToLinear( new Vector3( numbers[0], numbers[1], numbers[2] ) );
		return new Color( colour.x, colour.y, colour.z );
	}
}
