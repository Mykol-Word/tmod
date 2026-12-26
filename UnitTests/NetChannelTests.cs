using System;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class NetChannelTests
{
	private const int CHALLENGE = 1234;

	[TestMethod]
	public void CrcMatchesTheStandardCheckValue()
	{
		Assert.AreEqual( 0xcbf43926u, Crc32.Compute( Encoding.ASCII.GetBytes( "123456789" ) ) );
	}

	[TestMethod]
	public void SplitPacketsJoinInAnyOrder()
	{
		var packet = RandomBytes( new Random( 1 ), 5000 );
		packet[0] = 1;
		var parts = new PacketAssembler().Split( packet ).Reverse().ToList();
		var receiver = new PacketAssembler();

		foreach ( var part in parts.Take( parts.Count - 1 ) )
		{
			Assert.IsNull( receiver.Receive( part ) );
			Assert.IsNull( receiver.Receive( part ) );
		}

		CollectionAssert.AreEqual( packet, receiver.Receive( parts.Last() ) );
	}

	[TestMethod]
	public void ReliableDataSurvivesLossAndReordering()
	{
		var random = new Random( 2 );
		var wire_a = new List<byte[]>();
		var wire_b = new List<byte[]>();
		var a = new NetChannel( CHALLENGE, wire_a.Add );
		var b = new NetChannel( CHALLENGE, wire_b.Add );
		var sent = new[] { 10, 9000, 4096, 1, 30000 }.Select( size => RandomBytes( random, size ) ).ToList();
		var received = new List<byte[]>();

		b.OnMessages += reader =>
		{
			var data = reader.ReadBytes( reader.Remaining / 8 );

			// packets are padded with zeros, which only the unreliable part can be
			if ( data.Any( value => value != 0 ) )
				received.Add( data );
		};

		foreach ( var data in sent )
		{
			var writer = new BitWriter();
			writer.WriteBytes( data );
			a.SendReliable( writer );
		}

		for ( var i = 0; i < 400; i++ )
		{
			a.Transmit( new BitWriter() );
			b.Transmit( new BitWriter() );
			Deliver( random, wire_a, b );
			Deliver( random, wire_b, a );
		}

		CollectionAssert.AreEqual( sent.SelectMany( data => data ).ToArray(), received.SelectMany( data => data ).ToArray() );
	}

	[TestMethod]
	public void SmallReliableMessagesShareAPacket()
	{
		var wire = new List<byte[]>();
		var sender = new NetChannel( CHALLENGE, wire.Add );
		var receiver = new NetChannel( CHALLENGE, _ => { } );
		var received = new List<uint>();
		receiver.OnMessages += reader =>
		{
			while ( reader.Remaining >= 6 && reader.ReadBits( 6 ) is > 0 and var value )
				received.Add( value );
		};

		for ( var i = 1; i <= 50; i++ )
		{
			var writer = new BitWriter();
			writer.WriteBits( (uint)i, 6 );
			sender.SendReliable( writer );
		}

		Assert.IsTrue( sender.IsDue );
		sender.Transmit( new BitWriter() );
		Assert.IsFalse( sender.IsDue );
		receiver.Receive( wire.Single() );
		Assert.IsTrue( receiver.IsDue );
		CollectionAssert.AreEqual( Enumerable.Range( 1, 50 ).Select( value => (uint)value ).ToList(), received );
	}

	[TestMethod]
	public void DamagedAndRepeatedPacketsAreIgnored()
	{
		var wire = new List<byte[]>();
		var sender = new NetChannel( CHALLENGE, wire.Add );
		var receiver = new NetChannel( CHALLENGE, _ => { } );
		var count = 0;
		receiver.OnMessages += _ => count++;
		sender.Transmit( new BitWriter() );

		var damaged = wire[0].ToArray();
		damaged[^1] ^= 1;
		receiver.Receive( damaged );
		Assert.AreEqual( 0, count );

		receiver.Receive( wire[0] );
		receiver.Receive( wire[0] );
		Assert.AreEqual( 1, count );
	}

	[TestMethod]
	public void HostileDataNeverEscapesTheClient()
	{
		var random = new Random( 3 );

		for ( var i = 0; i < 3000; i++ )
		{
			byte[] handshake = null;
			var client = new GameClient( data => handshake ??= data, new SteamTicket( 1, [] ), GameClient.GAME_VERSION );
			client.Tick( 1 );
			var wire = new List<byte[]>();
			var server = new NetChannel( 0, wire.Add );

			client.Receive( MakeChallenge( handshake, 0 ) );
			client.Receive( [255, 255, 255, 255, (byte)'B', 0] );
			Assert.AreEqual( SignonState.Connected, client.State );

			var noise = new BitWriter();
			noise.WriteBits( (uint)random.Next( 34 ), 6 );
			noise.WriteBytes( RandomBytes( random, random.Next( 1, 200 ) ) );
			server.SendReliable( noise );
			server.Transmit( new BitWriter() );
			client.Receive( wire[0] );
			client.Receive( RandomBytes( random, random.Next( 60 ) ) );
			client.Receive( [254, 255, 255, 255, .. RandomBytes( random, 20 )] );
			client.Receive( [253, 255, 255, 255, 0x4c, 0x5a, 0x53, 0x53, 40, 0, 0, 0, .. RandomBytes( random, 30 )] );
		}
	}

	// some servers only take the answer to their latest challenge, and refuse older ones
	[TestMethod]
	public void EveryChallengeIsAnswered()
	{
		var sent = new List<byte[]>();
		var client = new GameClient( sent.Add, new SteamTicket( 1, [] ), GameClient.GAME_VERSION );
		var refusal = Connectionless.Begin( (byte)'9' );
		refusal.WriteInt( 0 );
		refusal.WriteString( "#GameUI_ServerRejectBadChallenge" );

		for ( var i = 1; i <= 3; i++ )
		{
			sent.Clear();
			client.Tick( i * 2 );
			client.Receive( MakeChallenge( sent.Single(), i ) );
			Assert.AreEqual( i, BitConverter.ToInt32( sent[1], 13 ) );
			client.Receive( refusal.ToArray() );
			Assert.AreEqual( SignonState.Challenge, client.State );
		}

		client.Receive( [255, 255, 255, 255, (byte)'l', .. System.Text.Encoding.ASCII.GetBytes( "Banned by server\n\0" )] );
		Assert.AreEqual( "Banned by server", client.DisconnectReason );
	}

	// returns a server's answer to a client's first packet
	private static byte[] MakeChallenge( byte[] request, int number )
	{
		var challenge = Connectionless.Begin( (byte)'A' );
		challenge.WriteInt( 1515145523 );
		challenge.WriteInt( number );
		challenge.WriteBytes( request.AsSpan( 5, 4 ).ToArray() );
		challenge.WriteInt( 2 );
		challenge.WriteUShort( 0 );
		challenge.WriteULong( 0 );
		challenge.WriteByte( 0 );
		return challenge.ToArray();
	}

	// delivers waiting packets in a random order, losing a third of them
	private static void Deliver( Random random, List<byte[]> wire, NetChannel target )
	{
		foreach ( var packet in wire.OrderBy( _ => random.Next() ) )
		{
			if ( random.Next( 3 ) > 0 )
				target.Receive( packet );
		}

		wire.Clear();
	}

	private static byte[] RandomBytes( Random random, int count )
	{
		var data = new byte[count];
		random.NextBytes( data );
		return data;
	}

	[TestMethod]
	public void OnlySilentServersTimeOut()
	{
		var client = new GameClient( _ => { }, new SteamTicket( 1, [] ), GameClient.GAME_VERSION );
		client.Tick( 1 );

		// the game itself was held up
		client.Tick( 100 );
		Assert.AreNotEqual( SignonState.None, client.State );

		for ( var time = 100; time < 135; time++ )
		{
			client.Tick( time );
		}

		Assert.AreEqual( SignonState.None, client.State );
	}
}
