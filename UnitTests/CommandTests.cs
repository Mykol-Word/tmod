using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class CommandTests
{
	private const int UNCHANGED_BITS = 20;

	[TestMethod]
	public void UnchangedCommandsAreOneBitPerField()
	{
		var writer = new BitWriter();
		new UserCommand { Number = 6, Tick = 11, Yaw = 90 }.Write( writer, new UserCommand { Number = 5, Tick = 10, Yaw = 90 } );
		Assert.AreEqual( UNCHANGED_BITS, writer.Position );
		Assert.IsTrue( writer.ToArray().All( value => value == 0 ) );
	}

	[TestMethod]
	public void ImpulsesAddTheirByte()
	{
		var writer = new BitWriter();
		new UserCommand { Number = 6, Tick = 11, Impulse = 154 }.Write( writer, new UserCommand { Number = 5, Tick = 10 } );
		var reader = new BitReader( writer.ToArray() );
		reader.Skip( 9 );
		Assert.IsTrue( reader.ReadBit() );
		Assert.AreEqual( 154, reader.ReadByte() );
		Assert.AreEqual( UNCHANGED_BITS + 8, writer.Position );
	}

	[TestMethod]
	public void PrefetchedSoundsAreMeasuredExactly()
	{
		var reader = new BitReader( new byte[4] );
		MessageSkipper.Skip( ServerMessage.Prefetch, reader );
		Assert.AreEqual( 14, reader.Position );
	}
}
