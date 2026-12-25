using System.IO;

// moves past messages that nothing handles yet, since every message must be measured to reach the next
public static class MessageSkipper
{
	private const int EDICT_BITS = 13;
	private const int CLASS_BITS = 9;
	private const int SOUND_BITS = 14;
	private const int LENGTH_BITS = 11;
	private const int ANGLE_BITS = 16;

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
			case ServerMessage.SetView:
				reader.Skip( EDICT_BITS );
				break;
			case ServerMessage.CrosshairAngle:
				reader.Skip( ANGLE_BITS * 3 );
				break;
			case ServerMessage.EntityMessage:
				reader.Skip( EDICT_BITS + CLASS_BITS );
				reader.Skip( (int)reader.ReadBits( LENGTH_BITS ) );
				break;
			case ServerMessage.Prefetch:
				reader.Skip( SOUND_BITS );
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
}
