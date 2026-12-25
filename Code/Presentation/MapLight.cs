using System;
using System.Threading;
using System.Threading.Tasks;
using Vector = System.Numerics.Vector3;

// lights a scene with what a map says about its own light, for as long as it is enabled
public sealed class MapLight : Component
{
	private const int PARTS = 1024;
	private const int CHANNELS = 4;
	private const int PIXEL = CHANNELS * 2;

	private LightmapTextures surfaces;
	private Texture space;
	private BBox bounds;

	// adds a map's light and reflections to an object, whose model renderers in the same scene then show it
	public static async Task<MapLight> Add( GameObject target, BspFile file, BspCollision collision, string key, Action<float> on_progress )
	{
		var lighting = await GameTask.RunInThreadAsync( () => new MapLighting( file, collision ) );
		var (light, cubes) = LightStore.Read( key, file.Lightmap.Light.Length * PIXEL, lighting.Cubes.Count * PIXEL ) ?? await WorkOut( file, lighting, key, on_progress );
		var counts = lighting.Counts;

		var shown = target.AddComponent<MapLight>( false );
		shown.bounds = new BBox( lighting.Low, lighting.High );
		shown.space = Texture.CreateVolume( counts.X, counts.Y, counts.Z * MapLighting.SIDES, ImageFormat.RGBA16161616F ).WithName( "map space light" ).WithData( cubes ).Finish();
		shown.surfaces = new LightmapTextures(
			MakePixel( 255, 255, 255, 255 ),
			MakePixel( 0, 0, 0, 0 ),
			Texture.Create( file.Lightmap.Width, file.Lightmap.Height, ImageFormat.RGBA16161616F ).WithName( "map surface light" ).WithData( light ).Finish(),
			// light from straight ahead, all of it even
			MakePixel( 128, 128, 255, 255 ) );
		shown.Enabled = true;
		MapReflections.Add( target, file.Reflections.Where( place => !file.IsInSky( place ) ), lighting );
		return shown;
	}

	// returns the light on a map's surfaces and in its space, and keeps it for the next time
	private static async Task<(byte[] Surfaces, byte[] Space)> WorkOut( BspFile file, MapLighting lighting, string key, Action<float> on_progress )
	{
		var step = lighting.ProbeCount / PARTS + 1;
		await InParts( part => lighting.LightProbes( Math.Min( part * step, lighting.ProbeCount ), Math.Min( step, Math.Max( 0, lighting.ProbeCount - part * step ) ) ), share => on_progress( share / 2 ) );
		await GameTask.RunInThreadAsync( lighting.FillClosedProbes );

		var faces = await GameTask.RunInThreadAsync( () => file.GetLitFaces().ToList() );
		await InParts( part => RemoveSun( lighting, faces, part ), share => on_progress( 0.5f + share / 2 ) );

		var light = await GameTask.RunInThreadAsync( () => Pack( file.Lightmap.Light ) );
		var cubes = await GameTask.RunInThreadAsync( () => Pack( GetSlices( lighting ) ) );
		LightStore.Write( key, light, cubes );
		return (light, cubes);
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

		if ( space is null )
			return;

		var volume = AddComponent<LightProbeVolume>();
		volume.Bounds = bounds;
		volume.Texture = space;
	}

	protected override void OnDisabled()
	{
		Scene.LightingMode = SceneLightingMode.IBL;
		GetComponent<LightProbeVolume>()?.Destroy();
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

	private static void RemoveSun( MapLighting lighting, List<(BspLightmap.Piece Piece, Vector Normal, Vector[] Points)> faces, int part )
	{
		for ( var i = part; i < faces.Count; i += PARTS )
		{
			lighting.RemoveSun( faces[i].Piece, faces[i].Normal, faces[i].Points );
		}
	}

	// returns the light of all probes towards one side after another
	private static IReadOnlyList<Vector> GetSlices( MapLighting lighting )
	{
		return Enumerable.Range( 0, lighting.Cubes.Count ).Select( i => lighting.Cubes[i % lighting.ProbeCount * MapLighting.SIDES + i / lighting.ProbeCount] ).ToArray();
	}

	// returns light as pixels
	private static byte[] Pack( IReadOnlyList<Vector> light )
	{
		var pixels = new byte[light.Count * PIXEL];

		for ( var i = 0; i < light.Count; i++ )
		{
			WriteHalf( pixels, i * CHANNELS, light[i].X );
			WriteHalf( pixels, i * CHANNELS + 1, light[i].Y );
			WriteHalf( pixels, i * CHANNELS + 2, light[i].Z );
			WriteHalf( pixels, i * CHANNELS + 3, 1 );
		}

		return pixels;
	}

	private static void WriteHalf( byte[] pixels, int index, float value )
	{
		BitConverter.TryWriteBytes( pixels.AsSpan( index * 2 ), (Half)value );
	}

	private static Texture MakePixel( byte r, byte g, byte b, byte a )
	{
		return Texture.Create( 1, 1 ).WithData( new[] { r, g, b, a } ).Finish();
	}
}
