// net messages a client sends, numbered as on the wire
public enum ClientMessage
{
	Disconnect = 1,
	File = 2,
	Tick = 3,
	StringCommand = 4,
	SetConVar = 5,
	SignonState = 6,
	ClientInfo = 8,
	ConVarValue = 13,
	Gmod = 18
}
