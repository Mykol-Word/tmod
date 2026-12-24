// how far joining a server has got
public enum SignonState : byte
{
	None,
	Challenge,
	Connected,
	New,
	PreSpawn,
	Spawn,
	Full,
	ChangeLevel
}
