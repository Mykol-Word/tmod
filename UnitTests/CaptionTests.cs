using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class CaptionTests
{
	[TestMethod]
	public void CaptionsAreFoundByTheNamesOfSounds()
	{
		var file = new CaptionFile( Make( "test.hello", "<clr:255,176,0>Hello" ) );
		Assert.AreEqual( "<clr:255,176,0>Hello", file.Find( "Test.Hello" ) );
		Assert.IsNull( file.Find( "test.other" ) );
	}

	[TestMethod]
	public void MarksAreTakenOut()
	{
		var caption = Caption.Read( "<sfx><norepeat:10><clr:255,176,0>[Door<cr>opens]" );
		Assert.AreEqual( "[Door\nopens]", caption.Text );
		Assert.AreEqual( ((byte)255, (byte)176, (byte)0), caption.Colour );
		Assert.IsTrue( caption.IsEffect );
		Assert.AreEqual( 10, caption.Rest );
		Assert.IsNull( Caption.Read( "<clr:300,0>x" ).Colour );
	}

	[TestMethod]
	public void BadCaptionFilesAreRefused()
	{
		Assert.ThrowsException<InvalidDataException>( () => new CaptionFile( new byte[10] ) );
		var cut = Make( "a", "b" );
		cut[16] = 200;
		Assert.ThrowsException<InvalidDataException>( () => new CaptionFile( cut ) );
		var outside = Make( "a", "b" );
		outside[28] = 200;
		Assert.IsNull( new CaptionFile( outside ).Find( "a" ) );
	}

	private static byte[] Make( string name, string text )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		var written = Encoding.Unicode.GetBytes( text + "\0" );
		writer.Write( "VCCD"u8 );

		foreach ( var number in new[] { 1, 1, 8192, 1, 36 } )
		{
			writer.Write( number );
		}

		writer.Write( Crc32.Compute( Encoding.Latin1.GetBytes( name ) ) );
		writer.Write( 0 );
		writer.Write( (ushort)0 );
		writer.Write( (ushort)written.Length );
		writer.Write( written );
		return stream.ToArray();
	}
}
