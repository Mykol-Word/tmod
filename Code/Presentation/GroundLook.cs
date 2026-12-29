// shows a gmod material on a model of our own, as it is on maps
public sealed class GroundLook : Component
{
	[RequireComponent] public ModelRenderer Renderer { get; set; }
	[Property, Description( "a gmod material" )] public string Material { get; set; } = "nature/grassfloor002a";
	[Property, Description( "how often the material repeats" )] public Vector2 Tiles { get; set; } = 50f;

	protected override void OnStart()
	{
		var look = StandInMaterials.For( Material ).CreateCopy();
		look.Set( "g_vTiles", Tiles );
		Renderer.MaterialOverride = look;
	}
}
