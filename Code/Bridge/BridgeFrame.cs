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
	Servers
}
