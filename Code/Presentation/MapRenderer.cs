// draws a piece of a map with the light the map was given when it was made
public sealed class MapRenderer : ModelRenderer
{
	protected override bool UsesAuthoredLightmapUVs => true;
}
