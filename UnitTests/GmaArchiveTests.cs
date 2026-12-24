using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class GmaArchiveTests
{
	[TestMethod]
	public void FilesAreReadByPath()
	{
		var gma = new GmaArchive( new MemoryStream( Build( "lua/a.lua", "materials/b.vmt" ) ) );
		Assert.AreEqual( "test addon", gma.Name );
		Assert.AreEqual( "materials/b.vmt", Encoding.UTF8.GetString( gma.Read( "Materials/B.vmt" ) ) );
	}

	[TestMethod]
	public void EscapingPathsAreRefused()
	{
		foreach ( var path in new[] { "../a.lua", "c:/a.lua", "/a.lua", "lua\\..\\..\\a.lua" } )
		{
			Assert.ThrowsException<InvalidDataException>( () => new GmaArchive( new MemoryStream( Build( path ) ) ), path );
		}
	}

	// returns a gma where every file contains its own path
	private static byte[] Build( params string[] paths )
	{
		var stream = new MemoryStream();
		var writer = new BinaryWriter( stream );
		writer.Write( 0x44414d47 );
		writer.Write( (byte)3 );
		writer.Write( 0L );
		writer.Write( 0L );
		writer.Write( Encoding.UTF8.GetBytes( "\0test addon\0description\0author\0" ) );
		writer.Write( 1 );

		for ( var i = 0; i < paths.Length; i++ )
		{
			writer.Write( i + 1 );
			writer.Write( Encoding.UTF8.GetBytes( paths[i] + "\0" ) );
			writer.Write( (long)paths[i].Length );
			writer.Write( 0 );
		}

		writer.Write( 0 );

		foreach ( var path in paths )
		{
			writer.Write( Encoding.UTF8.GetBytes( path ) );
		}

		return stream.ToArray();
	}
}
