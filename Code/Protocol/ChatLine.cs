// one line of chat, whose player is empty when the server itself is speaking
public sealed record ChatLine( string Player, string Text, bool IsTeam, bool IsDead );
