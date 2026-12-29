namespace TerrysMod;

// the addons steam has only because the bridge asked for them, which are deleted once the game has its own copy
public static class WorkshopCopies
{
	private static readonly string file = Path.Combine( Pairing.Folder, "workshop-copies.txt" );
	private static readonly HashSet<string> all = File.Exists( file ) ? File.ReadAllLines( file ).ToHashSet() : [];

	// remembers that an addon was not here before the bridge asked for it
	public static void Add( ulong id )
	{
		lock ( all )
		{
			if ( all.Add( $"{id}" ) )
				File.WriteAllLines( file, all );
		}
	}

	// deletes steam's copy of an addon, unless it was here before
	public static void Delete( ulong id, string place )
	{
		lock ( all )
		{
			if ( !all.Remove( $"{id}" ) )
				return;

			File.WriteAllLines( file, all );
		}

		if ( File.Exists( place ) )
			File.Delete( place );
		else if ( Path.GetFileName( place ) == $"{id}" && Directory.Exists( place ) )
			Directory.Delete( place, true );
	}
}
