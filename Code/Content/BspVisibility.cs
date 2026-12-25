// which parts of a map can be seen from which others, as worked out when it was made
public sealed class BspVisibility
{
	private const int OFFSETS_SIZE = 8;

	private readonly ByteView data;
	private readonly int count;

	public BspVisibility( byte[] lump )
	{
		data = new ByteView( lump );
		count = lump.Length == 0 ? 0 : data.Count( 0, OFFSETS_SIZE );
	}

	// returns the parts seen from one of them, or null if the map does not say
	public bool[] GetSeen( int part )
	{
		if ( part < 0 || part >= count )
			return null;

		var seen = new bool[count];
		var at = data.Int( 4 + part * OFFSETS_SIZE );

		// each byte holds eight parts, and a zero is followed by how many bytes are zero
		for ( var i = 0; i < count; at++ )
		{
			var bits = data.Byte( at );

			if ( bits == 0 )
			{
				i += System.Math.Max( (int)data.Byte( ++at ), 1 ) * 8;
				continue;
			}

			for ( var bit = 0; bit < 8 && i + bit < count; bit++ )
			{
				seen[i + bit] = (bits & 1 << bit) != 0;
			}

			i += 8;
		}

		return seen;
	}
}
