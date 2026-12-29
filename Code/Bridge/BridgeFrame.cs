// which bridges a game can use: raised when older ones no longer do, so that players are told to update
public static class BridgeVersion
{
	public const byte CURRENT = 1;
}

// first byte of every message between the game and the bridge, see docs/architecture.md
public enum BridgeFrame : byte
{
	Hello,
	Open,
	Datagram,
	Ticket,
	Error,
	Fetch,
	Progress,
	Chunk,
	Close,
	Servers,
	Voice,
	Host,
	Pair,
	Stored
}

// first byte after the type of a voice message: the game asks for all of them, the bridge answers with the last two
public enum VoiceFrame : byte
{
	Stop,
	Record,
	Decode
}
