// one line of chat, whose player is null when the server itself is speaking
public sealed record ChatLine( PlayerInfo Player, string Text, bool IsTeam, bool IsDead );
