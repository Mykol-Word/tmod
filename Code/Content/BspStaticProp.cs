using System;
using System.IO;
using Vector = System.Numerics.Vector3;

// a model that is part of the map, with pitch, yaw and roll in degrees and where it fades if it does
public sealed record BspStaticProp( string Model, Vector Position, Vector Angles, int Skin, bool IsSolid, FadeRange? Fade )
{
	private const int NAME_SIZE = 128;
	private const int SMALLEST = 56;
	private const int FADES = 1;

	// the leaves of the map it is in, or none if that is not known
	public IReadOnlyList<int> Leaves { get; init; } = [];

	// returns every prop in a map's list of them
	public static List<BspStaticProp> ReadAll( byte[] lump )
	{
		if ( lump.Length == 0 )
			return new();

		var file = new ByteView( lump );
		var name_count = file.Count( 0, NAME_SIZE );
		var names = Enumerable.Range( 0, name_count ).Select( i => file.Text( 4 + i * NAME_SIZE ).Replace( '\\', '/' ).ToLowerInvariant() ).ToList();
		var leaves = 4 + name_count * NAME_SIZE;
		var start = leaves + 4 + file.Count( leaves, 2 ) * 2;
		var count = file.Count( start, SMALLEST );

		// each version of the format made the entries larger, always at the end
		var size = count == 0 ? 0 : (lump.Length - start - 4) / count;

		if ( count > 0 && size < SMALLEST )
			throw new InvalidDataException( "list of static props is cut off" );

		return Enumerable.Range( 0, count ).Select( i => Read( file, start + 4 + i * size, names, leaves + 4 ) ).ToList();
	}

	private static BspStaticProp Read( ByteView file, int at, List<string> names, int leaves )
	{
		var name = file.UShort( at + 24 );

		if ( name >= names.Count )
			throw new InvalidDataException( $"static prop uses missing model {name}" );

		var end = file.Float( at + 40 );
		FadeRange? fade = (file.Byte( at + 31 ) & FADES) != 0 && end > 0 ? new FadeRange( file.Float( at + 36 ), end ) : null;
		var first = file.UShort( at + 26 );
		return new BspStaticProp( names[name], file.Vector( at ), file.Vector( at + 12 ), file.Int( at + 32 ), file.Byte( at + 30 ) != 0, fade )
		{
			Leaves = Enumerable.Range( first, file.UShort( at + 28 ) ).Select( i => (int)file.UShort( leaves + i * 2 ) ).ToList()
		};
	}
}
