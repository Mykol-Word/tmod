// one player's line on the scoreboard
public sealed record PlayerScore( int Index, string Name, long SteamId, int Kills, int Deaths, int Ping, bool IsAlive )
{
	private const string SCORES = "CPlayerResource";

	// returns everyone on the server, most kills first
	public static List<PlayerScore> GetAll( GameClient client )
	{
		var scores = new List<PlayerScore>();

		if ( client?.Entities.All.FirstOrDefault( entity => entity.Class.Name == SCORES ) is not { } values )
			return scores;

		for ( var i = 1; i <= client.MaxPlayers; i++ )
		{
			if ( values.GetInt( $"m_bConnected.{i:000}" ) == 0 || client.GetPlayer( i ) is not { } player )
				continue;

			scores.Add( new PlayerScore(
				i,
				player.Name,
				player.SteamId,
				values.GetInt( $"m_iScore.{i:000}" ),
				values.GetInt( $"m_iDeaths.{i:000}" ),
				values.GetInt( $"m_iPing.{i:000}" ),
				values.GetInt( $"m_bAlive.{i:000}" ) != 0 ) );
		}

		return scores.OrderByDescending( score => score.Kills ).ThenBy( score => score.Name ).ToList();
	}
}
