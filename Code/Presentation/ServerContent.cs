// everything the server and its addons provide, in the order gmod looks through it
public sealed class ServerContent
{
	public ContentFiles Files { get; } = new();
	public ContentMaterials Materials { get; }
	public ContentModels Models { get; }
	public ContentSounds Sounds { get; }

	public ServerContent()
	{
		Materials = new ContentMaterials( Files );
		Models = new ContentModels( Files, Materials );
		Sounds = new ContentSounds( Files );
	}
}
