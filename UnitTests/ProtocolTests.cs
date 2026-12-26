using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class ProtocolTests
{
	[TestMethod]
	public void BitsRoundTripAcrossByteBoundaries()
	{
		var writer = new BitWriter();
		writer.WriteBit( true );
		writer.WriteBits( 0x2a, 6 );
		writer.WriteInt( -12345 );
		writer.WriteFloat( 1.5f );
		writer.WriteVarInt( 300 );
		writer.WriteULong( 76561197960287930 );
		writer.WriteString( "gmod" );

		var reader = new BitReader( writer.ToArray() );
		Assert.IsTrue( reader.ReadBit() );
		Assert.AreEqual( 0x2au, reader.ReadBits( 6 ) );
		Assert.AreEqual( -12345, reader.ReadInt() );
		Assert.AreEqual( 1.5f, reader.ReadFloat() );
		Assert.AreEqual( 300u, reader.ReadVarInt() );
		Assert.AreEqual( 76561197960287930ul, reader.ReadULong() );
		Assert.AreEqual( "gmod", reader.ReadString() );
	}

	[TestMethod]
	public void SignedBitsKeepTheirSign()
	{
		var writer = new BitWriter();
		writer.WriteBits( 0b101, 3 );
		Assert.AreEqual( -3, new BitReader( writer.ToArray() ).ReadSignedBits( 3 ) );
	}

	[TestMethod]
	public void ReadingPastTheEndThrows()
	{
		Assert.ThrowsException<InvalidDataException>( () => new BitReader( new byte[1] ).ReadBits( 9 ) );
		Assert.ThrowsException<InvalidDataException>( () => new BitReader( new byte[1] ).ReadBytes( int.MaxValue ) );
	}

	[TestMethod]
	public void QueryChallengeIsNotAJoinChallenge()
	{
		byte[] packet = { 255, 255, 255, 255, (byte)'A', 1, 2, 3, 4 };
		Assert.AreEqual( 0x04030201, Challenge.ParseQuery( packet ) );
		Assert.IsNull( Challenge.Parse( packet ) );
	}

	// many servers leave out who they are to steam
	[TestMethod]
	public void ShortJoinChallengesAreRead()
	{
		var writer = Connectionless.Begin( (byte)'A' );
		writer.WriteInt( 1515145523 );
		writer.WriteInt( 7 );
		writer.WriteInt( 9 );
		writer.WriteInt( 3 );
		writer.WriteBytes( new byte[2] );
		var challenge = Challenge.Parse( writer.ToArray() );
		Assert.AreEqual( (7, 9, 3), (challenge.ServerChallenge, challenge.ClientChallenge, challenge.AuthProtocol) );
		Assert.AreEqual( 0ul, challenge.ServerSteamId );
	}

	[TestMethod]
	public void EventsArriveAsDescribed()
	{
		var list = new BitWriter();
		list.WriteBits( 7, 9 );
		list.WriteString( "player_hurt" );
		list.WriteBits( 4, 3 );
		list.WriteString( "health" );
		list.WriteBits( 1, 3 );
		list.WriteString( "weapon" );
		list.WriteBits( 6, 3 );
		list.WriteString( "silent" );
		list.WriteBits( 0, 3 );

		var events = new GameEvents();
		var told = 0;
		IReadOnlyDictionary<string, object> values = null;
		events.OnChanged += () => told++;
		events.OnEvent += ( _, found ) => values = found;
		events.ReadList( new BitReader( list.ToArray() ), 1 );

		Assert.IsFalse( events.Listen( "player_flew" ) );
		Assert.IsTrue( events.Listen( "player_hurt" ) );
		Assert.AreEqual( 2, told );

		var mask = new BitWriter();
		events.WriteWanted( mask );
		Assert.AreEqual( GameEvents.MAX_EVENTS, mask.Position );
		Assert.AreEqual( 1 << 7, mask.ToArray()[0] );

		var message = new BitWriter();
		message.WriteBits( 7, 9 );
		message.WriteUShort( unchecked( (ushort)-5 ) );
		message.WriteString( "crowbar" );
		message.WriteBit( true );
		events.Read( new BitReader( message.ToArray() ) );
		Assert.AreEqual( -5.0, values["health"] );
		Assert.AreEqual( "crowbar", values["weapon"] );
		Assert.AreEqual( true, values["silent"] );
	}

	[TestMethod]
	public void ReadsServersAsSteamDescribesThem()
	{
		var details = new byte[ListedServer.SIZE];
		BitConverter.GetBytes( (ushort)27016 ).CopyTo( details, 0 );
		new byte[] { 4, 3, 2, 1 }.CopyTo( details, 4 );
		BitConverter.GetBytes( 42 ).CopyTo( details, 8 );
		System.Text.Encoding.UTF8.GetBytes( "gm_construct" ).CopyTo( details, 46 );
		System.Text.Encoding.UTF8.GetBytes( "Dark RP" ).CopyTo( details, 78 );
		BitConverter.GetBytes( 12 ).CopyTo( details, 148 );
		BitConverter.GetBytes( 32 ).CopyTo( details, 152 );
		BitConverter.GetBytes( 2 ).CopyTo( details, 156 );
		details[160] = 1;
		System.Text.Encoding.UTF8.GetBytes( "a\nserver" ).CopyTo( details, 172 );
		System.Text.Encoding.UTF8.GetBytes( " gm:darkrp gmc:rp loc:gb ver:1" ).CopyTo( details, 236 );

		var server = ListedServer.Parse( details );
		Assert.AreEqual( "1.2.3.4:27016", server.Address );
		Assert.AreEqual( "aserver", server.Name );
		Assert.AreEqual( "gm_construct", server.Map );
		Assert.AreEqual( "Dark RP", server.GamemodeTitle );
		Assert.AreEqual( "darkrp", server.Gamemode );
		Assert.AreEqual( "gb", server.Country );
		Assert.AreEqual( (10, 32, true, 42), (server.Players, server.MaxPlayers, server.HasPassword, server.Ping) );
	}

	[TestMethod]
	public void ReadsWhoIsOnAServer()
	{
		var writer = Connectionless.Begin( (byte)'D' );
		writer.WriteByte( 1 );
		writer.WriteByte( 0 );
		writer.WriteString( "garry" );
		writer.WriteInt( 7 );
		writer.WriteFloat( 90 );
		var players = ServerPlayer.Parse( writer.ToArray() );
		Assert.AreEqual( new ServerPlayer( "garry", 7, 90 ), players[0] );
		Assert.IsNull( ServerPlayer.Parse( ServerPlayer.Request() ) );
	}
}
