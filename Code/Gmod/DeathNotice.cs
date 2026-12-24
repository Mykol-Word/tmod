// a death to show in the kill feed, whose attacker is empty if there was none
public sealed record DeathNotice( string Attacker, string Inflictor, string Victim )
{
	public bool IsAttackerNpc { get; init; }
	public bool IsVictimNpc { get; init; }

	// true if the player on this computer did it
	public bool IsMine { get; init; }
}
