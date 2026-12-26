using System;

// shows a map's own sky behind it: the pictures it names, or gmod's painted one as scripts change it
public sealed class SkyView : Component
{
	private const string SHADER = "shaders/source_sky.shader";
	private const string PAINTED = "painted";
	private const string SUN = "CSun";
	private const string LIGHT = "g_tSkyTexture";
	private const string BRIGHT = "_hdr";

	// the pattern that is drawn over the painted colours, as the shader numbers it
	private enum Pattern
	{
		None,
		Picture,
		Clouds,
		Stars
	}

	// each side's shader name and the end of its material's name
	private static readonly (string Side, string Suffix)[] SIDES =
	[
		("g_tRight", "rt"),
		("g_tLeft", "lf"),
		("g_tBack", "bk"),
		("g_tFront", "ft"),
		("g_tUp", "up"),
		("g_tDown", "dn")
	];

	private static readonly (string Setting, string Value)[] COLOURS =
	[
		("g_vTopColor", "$topcolor"),
		("g_vBottomColor", "$bottomcolor"),
		("g_vDuskColor", "$duskcolor"),
		("g_vGlowColor", "$suncolor"),
		("g_vGlowDirection", "$sunnormal")
	];

	private static readonly (string Setting, string Value)[] NUMBERS =
	[
		("g_flFadeBias", "$fadebias"),
		("g_flBrightness", "$hdrscale"),
		("g_flDuskScale", "$duskscale"),
		("g_flDuskIntensity", "$duskintensity"),
		("g_flGlowSize", "$sunsize"),
		("g_flPatternLayers", "$starlayers"),
		("g_flPatternScale", "$starscale"),
		("g_flPatternFade", "$starfade"),
		("g_flPatternPlace", "$starpos")
	];

	private readonly Dictionary<string, Vector3> shown = new();
	private SkyBox2D sky;
	private SkyOpenings openings;
	private Material usual;
	private Material material;
	private string name;

	// what the script writes the painted sky's colours on
	private LuaMaterial paint;

	public WorldView World { get; set; }

	protected override void OnStart()
	{
		sky = World.Map.Root.Scene.Get<SkyBox2D>();
		usual = sky.SkyMaterial;

		if ( World.Map.SkySides is null )
			return;

		openings = Scene.Camera.AddComponent<SkyOpenings>();
		openings.Sides = World.Map.SkySides;
	}

	protected override void OnDestroy()
	{
		openings?.Destroy();

		if ( sky.IsValid() )
			sky.SkyMaterial = usual;
	}

	protected override void OnUpdate()
	{
		var wanted = World.Client.ServerConVars.GetValueOrDefault( "sv_skyname", World.Map.SkyName ).ToLowerInvariant();

		if ( wanted != name )
			Change( wanted );

		if ( material is null )
			return;

		if ( name == PAINTED && World.Lua is not null )
			Paint();

		ShowSun();
	}

	// shows another sky, or the usual one if its files are not here
	private void Change( string wanted )
	{
		name = wanted;
		shown.Clear();
		material = MakeMaterial();
		sky.SkyMaterial = material ?? usual;
	}

	private Material MakeMaterial()
	{
		var made = Material.Create( $"sky {name}", SHADER );
		made.Set( LIGHT, usual.GetTexture( LIGHT ) );

		if ( name == PAINTED )
			return made;

		foreach ( var (side, suffix) in SIDES )
		{
			var picture = FindSide( suffix );

			// not every sky has a picture for below the ground
			if ( picture is null && suffix != "dn" )
			{
				Log.Info( $"the sky {name} is not here, so the usual one is shown" );
				return null;
			}

			made.Set( side, picture ?? Texture.Black );

			// the sides leave out their lower half if it would never be seen
			if ( suffix == "rt" )
				made.Set( "g_flSideHeight", picture.Height / (float)picture.Width );
		}

		made.Set( "g_flIsPainted", 0f );
		return made;
	}

	// returns the picture of one side, which in an installed gmod goes by the sky's name without what marks the brighter copy
	private Texture FindSide( string suffix )
	{
		if ( VmtFile.Load( $"skybox/{name}{suffix}", World.Content.Files ) is { } file )
			return World.Content.Materials.FindTexture( file.GetTexture( "$basetexture" ) ?? file.GetTexture( "$hdrbasetexture" ) );

		return World.Content.Materials.FindTexture( $"skybox/{name.Replace( BRIGHT, "" )}{suffix}" ) ?? World.Content.Materials.FindTexture( $"skybox/{name}{suffix}" );
	}

	// takes the colours from the script that keeps them, which addons can replace
	private void Paint()
	{
		paint ??= new LuaMaterial { Name = $"skybox/{PAINTED}", Shader = "g_sky", Proxies = [new KeyValues { Name = "SkyPaint" }], Meta = World.Lua.Api.GetClass( "IMaterial" ) };
		World.Lua.MaterialProxies.Run( paint, null );

		foreach ( var (setting, value) in COLOURS )
		{
			if ( paint.Values.TryGetValue( value, out var colour ) )
				Set( setting, MaterialApi.ReadVector( colour ) );
		}

		foreach ( var (setting, value) in NUMBERS )
		{
			if ( paint.Values.GetValueOrDefault( value ).TryNumber( out var number ) )
				Set( setting, new Vector3( (float)number ) );
		}

		var picture = paint.Values.GetValueOrDefault( "$startexture" ).Reference as LuaTexture;
		var texture = picture is null ? null : World.Content.Materials.FindTexture( picture.Name );
		var pattern = texture is not null ? Pattern.Picture : picture?.Wanted.Contains( "cloud" ) == true ? Pattern.Clouds : Pattern.Stars;

		if ( texture is not null )
			material.Set( "g_tPattern", texture );

		Set( "g_flPattern", new Vector3( (float)(picture is null ? Pattern.None : pattern) ) );
	}

	// draws the sun where the map's own is
	private void ShowSun()
	{
		var sun = World.Client.Entities.All.FirstOrDefault( entity => entity.Class.Name == SUN );
		var is_on = sun is not null && sun.GetInt( "m_bOn" ) != 0;
		var colour = is_on ? sun.GetInt( "m_clrRender" ) : 0;
		Set( "g_vSunColor", ContentMaterials.ToLinear( new Vector3( colour >> 24 & 0xff, colour >> 16 & 0xff, colour >> 8 & 0xff ) / byte.MaxValue ) );

		if ( is_on )
			Set( "g_vSunDirection", sun.GetVector( "m_vDirection" ) );
	}

	// changes a setting only when it differs, since the engine looks at the whole material again
	private void Set( string setting, Vector3 value )
	{
		if ( shown.TryGetValue( setting, out var last ) && last == value )
			return;

		shown[setting] = value;

		if ( setting.StartsWith( "g_fl" ) )
			material.Set( setting, value.x );
		else
			material.Set( setting, value );
	}
}
