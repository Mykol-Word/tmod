// a moment of what a player says, as steam packs it, and whether it is heard from where they are
public readonly record struct VoicePacket( int Player, bool HasPlace, byte[] Data )
{
	// returns what is in a message from the server, which counts players from 0
	public static VoicePacket Read( BitReader reader )
	{
		var player = reader.ReadByte() + 1;
		var has_place = reader.ReadByte() != 0;
		return new VoicePacket( player, has_place, reader.ReadPacked( reader.ReadUShort() ) );
	}
}
