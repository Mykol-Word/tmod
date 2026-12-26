using System;
using System.Threading;
using System.Threading.Tasks;
using Vector = System.Numerics.Vector3;

// lights a scene with what a map says about its own light, for as long as it is enabled
public sealed class MapLight : Component
{
	private const int PARTS = 1024;

	private LightmapTextures surfaces;
	private readonly List<(BBox Bounds, Texture Texture)> spaces = new();

	// what lamps that flicker or get switched shine on, and the texture it is in with all of its pixels
	private readonly List<(LightPart Part, Texture Texture, byte[] Pixels)> parts = new();
	private float[] shown_brightness = new float[LightPattern.STYLES];
	private long letter;
	private System.Threading.Tasks.Task changing = System.Threading.Tasks.Task.CompletedTask;

	// returns the pattern lamps of a style follow, which are off while there is none
	public Func<int, string> FindPattern { get; set; }

	// adds a map's light and reflections to an object, whose model renderers in the same scene then show it
	public static async Task<MapLight> Add( GameObject target, BspFile file, BspCollision collision, string key, Action<float> on_progress )
	{
		var lighting = await GameTask.RunInThreadAsync( () => new MapLighting( file, collision ) );
		var stored = await GameTask.RunInThreadAsync( () => LightStore.Read( key ) );

		if ( stored is null || !Fits( stored, file.Lightmap, lighting ) )
		{
			stored = await WorkOut( file, lighting, on_progress );
			LightStore.Write( key, stored );
		}

		var shown = target.AddComponent<MapLight>( false );
		var surfaces = Texture.Create( file.Lightmap.Width, file.Lightmap.Height, ImageFormat.RGBA16161616F ).WithName( "map surface light" ).WithData( stored[0] ).Finish();
		shown.surfaces = new LightmapTextures(
			MakePixel( 255, 255, 255, 255 ),
			MakePixel( 0, 0, 0, 0 ),
			surfaces,
			// light from straight ahead, all of it even
			MakePixel( 128, 128, 255, 255 ) );
		await shown.AddParts( file.Lightmap.Parts, surfaces, stored[0] );

		for ( var i = 0; i < lighting.Grids.Count; i++ )
		{
			var grid = lighting.Grids[i];
			var (cubes, lamps) = (stored[1 + i * 2], stored[2 + i * 2]);
			var space = Texture.CreateVolume( grid.Counts.X, grid.Counts.Y, grid.Counts.Z * ProbeGrid.SIDES, ImageFormat.RGBA16161616F ).WithName( "map space light" ).WithData( cubes ).Finish();
			shown.spaces.Add( (new BBox( grid.Low, grid.High ), space) );
			await shown.AddParts( await GameTask.RunInThreadAsync( () => LightPart.ReadAll( lamps ) ), space, cubes );
		}

		shown.Enabled = true;
		MapReflections.Add( target, file.Reflections.Where( place => !file.IsInSky( place ) ), lighting );
		return shown;
	}

	// returns true if stored light has the sizes that a map's light has
	private static bool Fits( List<byte[]> stored, BspLightmap sheet, MapLighting lighting )
	{
		return stored.Count == 1 + lighting.Grids.Count * 2
			&& stored[0].Length == sheet.Light.Length * LightPixels.SIZE
			&& lighting.Grids.Select( ( grid, i ) => stored[1 + i * 2].Length == grid.Count * ProbeGrid.SIDES * LightPixels.SIZE ).All( fits => fits );
	}

	// returns the light on a map's surfaces, and then for each grid what always reaches its probes and what changing lamps add
	private static async Task<List<byte[]>> WorkOut( BspFile file, MapLighting lighting, Action<float> on_progress )
	{
		await InParts( part => LightProbes( lighting, part ), share => on_progress( share / 2 ) );
		await GameTask.RunInThreadAsync( () => lighting.Grids.ToList().ForEach( grid => grid.FillClosedProbes() ) );

		var faces = await GameTask.RunInThreadAsync( () => file.GetLitFaces().ToList() );
		await InParts( part => RemoveSun( lighting, faces, part ), share => on_progress( 0.5f + share / 2 ) );

		return await GameTask.RunInThreadAsync( () => lighting.Grids
			.SelectMany( grid => new[] { LightPixels.Pack( grid.GetSlices() ), LightPart.Write( grid.FindParts() ) } )
			.Prepend( LightPixels.Pack( file.Lightmap.Light ) )
			.ToList() );
	}

	// remembers the parts of a texture that lamps which change add to
	private async Task AddParts( IReadOnlyList<LightPart> added, Texture texture, byte[] pixels )
	{
		await GameTask.RunInThreadAsync( () => added.ToList().ForEach( part => part.ReadSteady( pixels, texture.Width, texture.Height ) ) );
		parts.AddRange( added.Select( part => (part, texture, pixels) ) );
	}

	// shows the same light on surfaces in another scene
	public void AddTo( GameObject target )
	{
		var shown = target.AddComponent<MapLight>( false );
		shown.surfaces = surfaces;
		shown.Enabled = true;
	}

	protected override void OnEnabled()
	{
		Scene.LightingMode = SceneLightingMode.Lightmap;
		Scene.Lightmap.Textures = surfaces;

		for ( var i = 0; i < spaces.Count; i++ )
		{
			var volume = AddComponent<LightProbeVolume>();
			volume.Bounds = spaces[i].Bounds;
			volume.Texture = spaces[i].Texture;
			volume.Priority = i;
		}
	}

	protected override void OnDisabled()
	{
		Scene.LightingMode = SceneLightingMode.IBL;

		foreach ( var volume in GetComponents<LightProbeVolume>().ToList() )
		{
			volume.Destroy();
		}
	}

	protected override void OnDestroy()
	{
		parts.Clear();
		FindPattern = null;
	}

	protected override void OnUpdate()
	{
		if ( FindPattern is null || !changing.IsCompleted || parts.Count == 0 || letter == LightPattern.GetLetter( Time.Now ) )
			return;

		letter = LightPattern.GetLetter( Time.Now );
		var brightness = Enumerable.Range( 0, LightPattern.STYLES ).Select( style => LightPattern.GetBrightness( FindPattern( style ), letter ) ).ToArray();

		if ( !brightness.SequenceEqual( shown_brightness ) )
			changing = Change( brightness );
	}

	// shows lamps as bright as given, by their styles
	private async Task Change( float[] brightness )
	{
		var before = shown_brightness;
		shown_brightness = brightness;
		var mixed = await GameTask.RunInThreadAsync( () => parts
			.Where( lit => lit.Part.Layers.Keys.Any( style => before[style] != brightness[style] ) )
			.Select( lit => (lit.Part, lit.Texture, lit.Pixels, Mixed: Mix( lit.Part, lit.Texture, lit.Pixels, brightness )) )
			.ToList() );

		if ( !IsValid )
			return;

		foreach ( var (part, texture, _, pixels) in mixed.Where( change => change.Texture == surfaces.Irradiance ) )
		{
			texture.Update( pixels, part.Place.X, part.Place.Y, part.Size.X, part.Size.Y );
		}

		// the engine throws a volume away and makes it anew without any light if only a part of it is updated
		foreach ( var (_, texture, pixels, _) in mixed.Where( change => change.Texture != surfaces.Irradiance ).DistinctBy( change => change.Texture ) )
		{
			texture.Update3D( pixels, 0, 0, 0, texture.Width, texture.Height, texture.Depth );
		}
	}

	// returns the light of a part and puts it among the pixels of its texture
	private static byte[] Mix( LightPart part, Texture texture, byte[] pixels, float[] brightness )
	{
		var mixed = part.Mix( brightness );
		part.Put( mixed, pixels, texture.Width, texture.Height );
		return mixed;
	}

	// does all parts of some work on many threads at once, telling how much of it is done
	private static Task InParts( Action<int> work, Action<float> on_progress )
	{
		var done = 0;

		return GameTask.WhenAll( Enumerable.Range( 0, PARTS ).Select( part => GameTask.RunInThreadAsync( () =>
		{
			work( part );
			on_progress( Interlocked.Increment( ref done ) / (float)PARTS );
		} ) ) );
	}

	private static void LightProbes( MapLighting lighting, int part )
	{
		foreach ( var grid in lighting.Grids )
		{
			var step = grid.Count / PARTS + 1;
			var first = Math.Min( part * step, grid.Count );
			lighting.LightProbes( grid, first, Math.Min( step, grid.Count - first ) );
		}
	}

	private static void RemoveSun( MapLighting lighting, List<(BspLightmap.Piece Piece, Vector Normal, Vector[] Points)> faces, int part )
	{
		for ( var i = part; i < faces.Count; i += PARTS )
		{
			lighting.RemoveSun( faces[i].Piece, faces[i].Normal, faces[i].Points );
		}
	}

	private static Texture MakePixel( byte r, byte g, byte b, byte a )
	{
		return Texture.Create( 1, 1 ).WithData( new[] { r, g, b, a } ).Finish();
	}
}
