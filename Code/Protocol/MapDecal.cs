using Vector = System.Numerics.Vector3;

// a mark the map has from the start, on the world or on the entity with a number
public readonly record struct MapDecal( Vector Place, int Decal, int Entity )
{
	private const int EDICT_BITS = 13;
	private const int MODEL_BITS = 14;
	private const int DECAL_BITS = 9;

	// reads the body of a decal message
	public static MapDecal Read( BitReader reader )
	{
		var place = PropertyReader.ReadPosition( reader );
		var decal = (int)reader.ReadBits( DECAL_BITS );
		var entity = 0;

		if ( reader.ReadBit() )
		{
			entity = (int)reader.ReadBits( EDICT_BITS );
			reader.Skip( MODEL_BITS );
		}

		reader.ReadBit();
		return new MapDecal( place, decal, entity );
	}
}
