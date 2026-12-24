using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class SoundCueTests
{
	// messages a real server sent for button14.wav, sound number 23, from entity 174
	[TestMethod]
	[DataRow( "B9821780403011067FFA07", 84, 0, 0, 1f, 75, 1f )]
	[DataRow( "B9821780400A3211067FFA07", 92, 0, 0, 1f, 75, 1.3f )]
	[DataRow( "B982178040B560220CFEF40F", 93, 0, 0, 1f, 90, 1f )]
	[DataRow( "B98217C00008041361F0A77F", 96, 1, 0, 1f, 75, 1f )]
	[DataRow( "B98217000826C2E04FFF00", 81, 0, 6, 1f, 75, 1f )]
	public void ReadsServerSounds( string hex, int bits, int flags, int channel, float volume, int level, float pitch )
	{
		var cue = Read( hex, bits );
		Assert.AreEqual( 174, cue.Entity );
		Assert.AreEqual( 23, cue.Number );
		Assert.AreEqual( flags, (int)cue.Flags );
		Assert.AreEqual( channel, cue.Channel );
		Assert.AreEqual( volume, cue.Volume, 0.01f );
		Assert.AreEqual( level, cue.Level );
		Assert.AreEqual( pitch, cue.Pitch, 0.01f );
		Assert.AreEqual( new System.Numerics.Vector3( 1096, -504, -96 ), cue.Origin );
	}

	[TestMethod]
	public void ReadsStops()
	{
		var cue = Read( "B9821740020800", 49 );
		Assert.AreEqual( SoundFlags.Stop, cue.Flags );
		Assert.AreEqual( 0f, cue.Volume );
	}

	[TestMethod]
	public void RefusesLeftoverData()
	{
		Assert.ThrowsException<System.IO.InvalidDataException>( () => Read( "B9821780403011067FFA07FFFF", 100 ) );
	}

	private static SoundCue Read( string hex, int bits )
	{
		var writer = new BitWriter();
		writer.WriteBit( false );
		writer.WriteBits( 1, 8 );
		writer.WriteBits( (uint)bits, 16 );
		var data = new BitReader( Convert.FromHexString( hex ) );

		for ( var i = 0; i < bits; i++ )
		{
			writer.WriteBit( data.ReadBit() );
		}

		return SoundCue.Read( new BitReader( writer.ToArray() ) )[0];
	}
}
