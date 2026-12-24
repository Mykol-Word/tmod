using System;
using System.IO;
using System.Numerics;
using System.Text;
using Vector = System.Numerics.Vector3;

// reads entity property values as the source engine packs them
public static class PropertyReader
{
	private const int STRING_LENGTH_BITS = 9;
	private const int INTEGER_BITS = 14;
	private const int INTEGER_BITS_MP = 11;
	private const int FRACTION_BITS = 5;
	private const int FRACTION_BITS_LOW = 3;
	private const int NORMAL_BITS = 11;
	private const int GMOD_ENTRY_BITS = 12;
	private const int GMOD_TYPE_BITS = 3;
	private const int HANDLE_BITS = 23;

	// returns the next value of a property, where the last one is only needed for gmod's tables
	public static PropertyValue Read( EntityProperty property, BitReader reader, PropertyValue last )
	{
		switch ( property.Type )
		{
			case PropertyType.Int:
				return new PropertyValue { Int = ReadInt( property, reader ) };
			case PropertyType.Float:
				return new PropertyValue { Vector = new Vector( ReadFloat( property, reader ), 0, 0 ) };
			case PropertyType.Vector:
				return new PropertyValue { Vector = ReadVector( property, reader ) };
			case PropertyType.VectorXY:
				return new PropertyValue { Vector = new Vector( ReadFloat( property, reader ), ReadFloat( property, reader ), 0 ) };
			case PropertyType.String:
				return new PropertyValue { Object = ReadText( reader ) };
			case PropertyType.Array:
				return new PropertyValue { Object = ReadArray( property, reader ) };
			case PropertyType.GmodTable:
				return new PropertyValue { Object = ReadGmodTable( reader, last.Object as IReadOnlyDictionary<int, GmodValue> ) };
			default:
				throw new InvalidDataException( $"property {property.Name} cannot be sent" );
		}
	}

	private static int ReadInt( EntityProperty property, BitReader reader )
	{
		var is_unsigned = property.Has( PropertyFlags.Unsigned );

		if ( !property.Has( PropertyFlags.VarInt ) )
			return is_unsigned ? (int)reader.ReadBits( property.Bits ) : reader.ReadSignedBits( property.Bits );

		var value = reader.ReadVarInt();
		return is_unsigned ? (int)value : (int)(value >> 1) ^ -(int)(value & 1);
	}

	private static float ReadFloat( EntityProperty property, BitReader reader )
	{
		if ( property.Has( PropertyFlags.Coord ) )
			return ReadCoordinate( reader );

		if ( property.Has( PropertyFlags.CoordMP | PropertyFlags.CoordMPLowPrecision | PropertyFlags.CoordMPIntegral ) )
			return ReadCoordinateMP( property, reader );

		if ( property.Has( PropertyFlags.NoScale ) )
			return reader.ReadFloat();

		if ( property.Has( PropertyFlags.Normal ) )
			return ReadNormal( reader );

		var share = reader.ReadBits( property.Bits ) / (float)((1ul << property.Bits) - 1);
		return property.Low + (property.High - property.Low) * share;
	}

	private static Vector ReadVector( EntityProperty property, BitReader reader )
	{
		var x = ReadFloat( property, reader );
		var y = ReadFloat( property, reader );

		if ( !property.Has( PropertyFlags.Normal ) )
			return new Vector( x, y, ReadFloat( property, reader ) );

		// the length of a normal is known, so only the sign of its last part is sent
		var z = MathF.Sqrt( MathF.Max( 0, 1 - x * x - y * y ) );
		return new Vector( x, y, reader.ReadBit() ? -z : z );
	}

	// returns a world coordinate
	public static float ReadCoordinate( BitReader reader )
	{
		var has_integer = reader.ReadBit();
		var has_fraction = reader.ReadBit();

		if ( !has_integer && !has_fraction )
			return 0;

		var is_negative = reader.ReadBit();
		var value = has_integer ? reader.ReadBits( INTEGER_BITS ) + 1f : 0f;

		if ( has_fraction )
			value += reader.ReadBits( FRACTION_BITS ) / (float)(1 << FRACTION_BITS);

		return is_negative ? -value : value;
	}

	// returns a position whose empty axes are left out
	public static Vector ReadPosition( BitReader reader )
	{
		var axes = new[] { reader.ReadBit(), reader.ReadBit(), reader.ReadBit() };
		return new Vector( axes[0] ? ReadCoordinate( reader ) : 0, axes[1] ? ReadCoordinate( reader ) : 0, axes[2] ? ReadCoordinate( reader ) : 0 );
	}

	// returns a world coordinate in the form made for multiplayer, which is shorter near the middle of the map
	private static float ReadCoordinateMP( EntityProperty property, BitReader reader )
	{
		var integer_bits = reader.ReadBit() ? INTEGER_BITS_MP : INTEGER_BITS;
		var has_integer = reader.ReadBit();

		if ( property.Has( PropertyFlags.CoordMPIntegral ) )
		{
			if ( !has_integer )
				return 0;

			var is_below = reader.ReadBit();
			var whole = reader.ReadBits( integer_bits ) + 1f;
			return is_below ? -whole : whole;
		}

		var is_negative = reader.ReadBit();
		var value = has_integer ? reader.ReadBits( integer_bits ) + 1f : 0f;
		var fraction_bits = property.Has( PropertyFlags.CoordMPLowPrecision ) ? FRACTION_BITS_LOW : FRACTION_BITS;
		value += reader.ReadBits( fraction_bits ) / (float)(1 << fraction_bits);
		return is_negative ? -value : value;
	}

	// returns a number from -1 to 1
	private static float ReadNormal( BitReader reader )
	{
		var is_negative = reader.ReadBit();
		var value = reader.ReadBits( NORMAL_BITS ) / (float)((1 << NORMAL_BITS) - 1);
		return is_negative ? -value : value;
	}

	private static string ReadText( BitReader reader )
	{
		return Encoding.UTF8.GetString( reader.ReadBytes( (int)reader.ReadBits( STRING_LENGTH_BITS ) ) );
	}

	private static PropertyValue[] ReadArray( EntityProperty property, BitReader reader )
	{
		var values = new PropertyValue[reader.ReadBits( BitOperations.Log2( (uint)property.Elements ) + 1 )];

		if ( values.Length > property.Elements )
			throw new InvalidDataException( $"{values.Length} elements in {property.Name}" );

		for ( var i = 0; i < values.Length; i++ )
		{
			values[i] = Read( property.Element, reader, default );
		}

		return values;
	}

	// returns the variables lua has networked on an entity, by the number of their name
	private static Dictionary<int, GmodValue> ReadGmodTable( BitReader reader, IReadOnlyDictionary<int, GmodValue> last )
	{
		var count = reader.ReadBits( GMOD_ENTRY_BITS );
		var is_complete = reader.ReadBit();
		var values = is_complete || last is null ? new Dictionary<int, GmodValue>() : new Dictionary<int, GmodValue>( last );

		for ( var i = 0; i < count; i++ )
		{
			values[(int)reader.ReadBits( GMOD_ENTRY_BITS )] = ReadGmodValue( reader );
		}

		return values;
	}

	// returns one lua value after the number that tells its type
	private static GmodValue ReadGmodValue( BitReader reader )
	{
		var type = (GmodValueType)reader.ReadBits( GMOD_TYPE_BITS );

		return new GmodValue( type, type switch
		{
			GmodValueType.None => default,
			GmodValueType.Float => new PropertyValue { Vector = new Vector( reader.ReadFloat(), 0, 0 ) },
			GmodValueType.Int => new PropertyValue { Int = reader.ReadInt() },
			GmodValueType.Bool => new PropertyValue { Int = reader.ReadBit() ? 1 : 0 },
			GmodValueType.Vector or GmodValueType.Angle => new PropertyValue { Vector = new Vector( reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat() ) },
			GmodValueType.Entity => new PropertyValue { Int = (int)reader.ReadBits( HANDLE_BITS ) },
			_ => new PropertyValue { Object = ReadText( reader ) }
		} );
	}
}
