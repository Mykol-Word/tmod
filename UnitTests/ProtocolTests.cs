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
}
