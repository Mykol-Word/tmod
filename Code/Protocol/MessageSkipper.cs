using System.IO;

// moves past messages that nothing handles yet, since every message must be measured to reach the next
public static class MessageSkipper
{
	private const int EDICT_BITS = 13;
	private const int CLASS_BITS = 9;
	private const int MODEL_BITS = 14;
	private const int DECAL_BITS = 9;
	private const int SOUND_BITS = 13;
	private const int EVENT_BITS = 9;
	private const int LENGTH_BITS = 11;
	private const int ANGLE_BITS = 16;
	private const int COORD_INTEGER_BITS = 14;
	private const int COORD_FRACTION_BITS = 5;

	// moves past the body of a message, throwing if its layout is unknown
	public static void Skip( ServerMessage message, BitReader reader )
	{
		switch ( message )
		{
			case ServerMessage.SendTable:
				reader.ReadBit();
				reader.Skip( reader.ReadUShort() );
				break;
			case ServerMessage.ClassInfo:
				SkipClassInfo( reader );
				break;
			case ServerMessage.SetPause:
				reader.ReadBit();
				break;
			case ServerMessage.VoiceInit:
				reader.ReadString();
				if ( reader.ReadByte() == byte.MaxValue )
					reader.ReadUShort();
				break;
			case ServerMessage.VoiceData:
				reader.ReadUShort();
				reader.Skip( reader.ReadUShort() );
				break;
			case ServerMessage.Sounds:
				SkipSounds( reader );
				break;
			case ServerMessage.SetView:
				reader.Skip( EDICT_BITS );
				break;
			case ServerMessage.FixAngle:
				reader.Skip( 1 + ANGLE_BITS * 3 );
				break;
			case ServerMessage.CrosshairAngle:
				reader.Skip( ANGLE_BITS * 3 );
				break;
			case ServerMessage.Decal:
				SkipDecal( reader );
				break;
			case ServerMessage.UserMessage:
				reader.ReadByte();
				reader.Skip( (int)reader.ReadBits( LENGTH_BITS ) );
				break;
			case ServerMessage.EntityMessage:
				reader.Skip( EDICT_BITS + CLASS_BITS );
				reader.Skip( (int)reader.ReadBits( LENGTH_BITS ) );
				break;
			case ServerMessage.GameEvent:
				reader.Skip( (int)reader.ReadBits( LENGTH_BITS ) );
				break;
			case ServerMessage.TempEntities:
				reader.ReadByte();
				reader.Skip( (int)reader.ReadVarInt() );
				break;
			case ServerMessage.Prefetch:
				reader.Skip( SOUND_BITS );
				break;
			case ServerMessage.GameEventList:
				reader.Skip( EVENT_BITS );
				reader.Skip( (int)reader.ReadBits( 20 ) );
				break;
			case ServerMessage.KeyValues:
				reader.ReadBytes( reader.ReadInt() );
				break;
			default:
				throw new InvalidDataException( $"unknown net message {(int)message}" );
		}
	}

	// moves past the list of entity classes
	private static void SkipClassInfo( BitReader reader )
	{
		var count = reader.ReadUShort();

		if ( reader.ReadBit() )
			return;

		var id_bits = System.Numerics.BitOperations.Log2( count ) + 1;

		for ( var i = 0; i < count; i++ )
		{
			reader.Skip( id_bits );
			reader.ReadString();
			reader.ReadString();
		}
	}

	// moves past one reliable sound or a batch of others
	private static void SkipSounds( BitReader reader )
	{
		var is_reliable = reader.ReadBit();

		if ( !is_reliable )
			reader.ReadByte();

		reader.Skip( (int)reader.ReadBits( is_reliable ? 8 : 16 ) );
	}

	// moves past a decal's position and what it is stuck to
	private static void SkipDecal( BitReader reader )
	{
		var axes = new[] { reader.ReadBit(), reader.ReadBit(), reader.ReadBit() };

		foreach ( var has_axis in axes )
		{
			if ( has_axis )
				SkipCoordinate( reader );
		}

		reader.Skip( DECAL_BITS );

		if ( reader.ReadBit() )
			reader.Skip( EDICT_BITS + MODEL_BITS );

		reader.ReadBit();
	}

	// moves past one world coordinate
	private static void SkipCoordinate( BitReader reader )
	{
		var has_integer = reader.ReadBit();
		var has_fraction = reader.ReadBit();

		if ( has_integer || has_fraction )
			reader.ReadBit();

		reader.Skip( (has_integer ? COORD_INTEGER_BITS : 0) + (has_fraction ? COORD_FRACTION_BITS : 0) );
	}
}
