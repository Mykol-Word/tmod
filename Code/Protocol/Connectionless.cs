// packets exchanged outside a netchannel, marked by a header of -1
public static class Connectionless
{
	private const int HEADER = -1;
	private const int HEADER_BYTES = 5;

	// returns a writer already holding the header and packet type
	public static BitWriter Begin( byte type )
	{
		var writer = new BitWriter();
		writer.WriteInt( HEADER );
		writer.WriteByte( type );
		return writer;
	}

	// returns a reader just past the packet type, or null if the packet is not of that type
	public static BitReader Open( byte[] packet, byte type )
	{
		if ( packet.Length < HEADER_BYTES )
			return null;

		var reader = new BitReader( packet );
		return reader.ReadInt() == HEADER && reader.ReadByte() == type ? reader : null;
	}
}
