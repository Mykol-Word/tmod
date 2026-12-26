// the latest lines of the console gmod would have
public static class ConsoleLog
{
	private const int MOST = 300;

	private static readonly Queue<(string Text, bool IsWarning)> lines = new();

	public static IReadOnlyCollection<(string Text, bool IsWarning)> Lines => lines;

	// how many lines there ever were
	public static int Count { get; private set; }

	public static void Add( string text, bool is_warning = false )
	{
		foreach ( var line in text.Split( '\n' ) )
		{
			lines.Enqueue( (line, is_warning) );
			Count++;
		}

		while ( lines.Count > MOST )
		{
			lines.Dequeue();
		}
	}
}
