// another server the one being played on wants to send the player to, which only they can agree to
public static class JoinOffer
{
	private const string PORT = ":27015";
	private const int MAX_LENGTH = 128;

	private static readonly HashSet<string> declined = new();

	// where to, or null if there is nothing to answer
	public static string Address { get; private set; }

	// shows the question, unless it was answered with no before or the address cannot be one
	public static void Ask( string address )
	{
		address = address.Trim();

		if ( address.Length is 0 or > MAX_LENGTH || !address.All( letter => char.IsAsciiLetterOrDigit( letter ) || letter is '.' or '-' or ':' ) )
		{
			Log.Warning( "the server asked to join an address that cannot be one" );
			return;
		}

		if ( !address.Contains( ':' ) )
			address += PORT;

		if ( Address is null && !declined.Contains( address ) )
			Address = address;
	}

	public static void Accept()
	{
		var address = Address;
		Clear();
		_ = ServerSession.Connect( address );
	}

	public static void Decline()
	{
		declined.Add( Address );
		Address = null;
	}

	// forgets what a server asked for
	public static void Clear()
	{
		declined.Clear();
		Address = null;
	}
}
