// asks for a glow around objects, which the camera's halos draw
public sealed class Halo : Component
{
	[Property] public List<Renderer> Targets { get; set; } = [];
	[Property] public Color Colour { get; set; } = Color.White;
	[Property, Description( "where something is in front of them" )] public Color HiddenColour { get; set; } = Color.Transparent;
	[Property, Description( "how far it reaches, in pixels of a screen 1080 high" )] public float Width { get; set; } = 4f;
}
