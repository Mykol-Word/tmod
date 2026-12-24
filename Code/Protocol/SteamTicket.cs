// proof of who the player is, issued by steam for one server
public sealed record SteamTicket( ulong SteamId, byte[] Data );
