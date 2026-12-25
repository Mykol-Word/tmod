using System;

// the only object in the scene that is drawn as a map's distant skybox
public sealed class SkyRoom : Component
{
	private const string SCENE = "scenes/sky_room.scene";

	private static Action<GameObject> fill;
	private static SkyBox2D backdrop;

	// draws a skybox around the map, with what the given function adds to it
	public static void Show( GameObject root, BspSky sky, Action<GameObject> fill )
	{
		SkyRoom.fill = fill;
		backdrop = root.Scene.Get<SkyBox2D>();

		var target = new GameObject( root, true, "distant skybox" );
		target.WorldPosition = -(Vector3)sky.Origin * sky.Scale;
		target.WorldScale = sky.Scale;
		target.AddComponent<Skybox3D>().SkyboxScene = ResourceLibrary.Get<SceneFile>( SCENE );
	}

	protected override void OnStart()
	{
		fill( GameObject );

		// the engine takes the sky behind the room from the room
		var sky = AddComponent<SkyBox2D>();
		sky.SkyMaterial = backdrop.SkyMaterial;
		sky.Tint = backdrop.Tint;
		(fill, backdrop) = (null, null);
	}
}
