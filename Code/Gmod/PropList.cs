// a named list of props in the spawn menu
public sealed class PropList
{
	private const string FILE = "spawnlists/props.json";

	public sealed record Group( string Title, List<string> Models );

	public string Title { get; set; }
	public List<Group> Groups { get; set; }

	// returns every list that ships with the game
	public static List<PropList> LoadAll()
	{
		return FileSystem.Mounted.ReadJson<List<PropList>>( FILE );
	}
}
