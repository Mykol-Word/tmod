using System;
using System.IO;
using System.Linq;
using Vector = System.Numerics.Vector3;
using Vector2D = System.Numerics.Vector2;

// how a piece of ground detail is made of its picture
public enum DetailShape
{
	Model,
	Card,
	Cross,
	Triangle
}

// which way a piece of ground detail looks
public enum DetailFacing
{
	Fixed,
	Viewer,
	ViewerUpright
}

// a part of the detail picture, with where its upper left and lower right are around what it stands on
public readonly record struct DetailPicture( Vector2D High, Vector2D Low, Vector2D HighPlace, Vector2D LowPlace );

// a tuft of grass, pebble or other small thing a map has on its ground, which is either a model or a picture
public sealed record BspDetail( DetailShape Shape, DetailFacing Facing, string Model, DetailPicture Picture, Vector Position, Vector Angles, float Scale, float Lean, float Spread )
{
	public const int VERSION = 4;
	private const int NAME_SIZE = 128;
	private const int PICTURE_SIZE = 32;
	private const int SIZE = 52;
	private const float MOST = 255f;

	// returns every piece in a map's list of them
	public static List<BspDetail> ReadAll( byte[] lump )
	{
		if ( lump.Length == 0 )
			return new();

		var file = new ByteView( lump );
		var name_count = file.Count( 0, NAME_SIZE );
		var names = Enumerable.Range( 0, name_count ).Select( i => file.Text( 4 + i * NAME_SIZE ).Replace( '\\', '/' ).ToLowerInvariant() ).ToList();
		var second = 4 + name_count * NAME_SIZE;
		var picture_count = file.Count( second, PICTURE_SIZE );
		var pictures = Enumerable.Range( 0, picture_count ).Select( i => ReadPicture( file, second + 4 + i * PICTURE_SIZE ) ).ToList();
		var third = second + 4 + picture_count * PICTURE_SIZE;
		return Enumerable.Range( 0, file.Count( third, SIZE ) ).Select( i => Read( file, third + 4 + i * SIZE, names, pictures, i % 2 == 1 ) ).ToList();
	}

	private static DetailPicture ReadPicture( ByteView file, int at )
	{
		Vector2D Pair( int offset )
		{
			return new Vector2D( file.Float( at + offset ), file.Float( at + offset + 4 ) );
		}

		return new DetailPicture( Pair( 0 ), Pair( 8 ), Pair( 16 ), Pair( 24 ) );
	}

	// reads a piece, whose picture is the other way around for every second one
	private static BspDetail Read( ByteView file, int at, List<string> names, List<DetailPicture> pictures, bool is_mirrored )
	{
		var index = file.UShort( at + 24 );
		var shape = (DetailShape)file.Byte( at + 44 );
		var facing = (DetailFacing)file.Byte( at + 40 );

		if ( !Enum.IsDefined( shape ) || !Enum.IsDefined( facing ) || index >= (shape == DetailShape.Model ? names.Count : pictures.Count) )
			throw new InvalidDataException( $"ground detail of kind {shape} uses missing picture {index}" );

		var picture = shape == DetailShape.Model ? default : pictures[index];

		if ( is_mirrored )
			picture = picture with { HighPlace = picture.HighPlace with { X = picture.LowPlace.X }, LowPlace = picture.LowPlace with { X = picture.HighPlace.X } };

		return new BspDetail( shape, facing, shape == DetailShape.Model ? names[index] : "", picture, file.Vector( at ), file.Vector( at + 12 ), file.Float( at + 48 ), file.Byte( at + 38 ), file.Byte( at + 39 ) / MOST );
	}
}
