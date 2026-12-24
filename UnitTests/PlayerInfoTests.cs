using System;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class PlayerInfoTests
{
	private const int NAME_SIZE = 128;
	private const int ID_START = 132;
	private const int SIZE = 324;

	[TestMethod]
	public void ReadsNameAndSteamId()
	{
		var player = PlayerInfo.Parse( Build( "gordon", "STEAM_0:1:2345" ) );
		Assert.AreEqual( "gordon", player.Name );
		Assert.AreEqual( 76561197960265728 + 2345 * 2 + 1, player.SteamId );
	}

	[TestMethod]
	public void BotsHaveNoSteamId()
	{
		Assert.AreEqual( 0, PlayerInfo.Parse( Build( "bot", "BOT" ) ).SteamId );
	}

	[TestMethod]
	public void TheScoreboardHasItsNumbers()
	{
		var scores = ClassLayout.Parse( ClassTables.TEXT ).Classes.Single( type => type.Name == "CPlayerResource" );

		foreach ( var name in new[] { "m_iPing.001", "m_iScore.001", "m_iDeaths.001", "m_bConnected.128", "m_bAlive.128" } )
		{
			Assert.IsTrue( scores.FindSlot( name ) >= 0, name );
		}
	}

	// returns a player table entry as the server lays it out
	private static byte[] Build( string name, string id )
	{
		var data = new byte[SIZE];
		Encoding.UTF8.GetBytes( name ).AsSpan( 0, Math.Min( name.Length, NAME_SIZE - 1 ) ).CopyTo( data );
		Encoding.UTF8.GetBytes( id ).CopyTo( data, ID_START );
		return data;
	}
}
