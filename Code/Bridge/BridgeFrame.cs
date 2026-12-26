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
	Host
}

// first byte after the type of a voice message: the game asks for all of them, the bridge answers with the last two
public enum VoiceFrame : byte
{
	Stop,
	Record,
	Decode
}
