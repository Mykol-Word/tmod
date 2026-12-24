using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class MapTests
{
	[TestMethod]
	public void EntityTextBecomesKeys()
	{
		var entities = BspEntity.ParseAll( "{\n\"classname\" \"light\"\n\"origin\" \"1 -2.5 3\"\n}\n{\n\"classname\" \"a{b}\"\n}\n\0" );
		Assert.AreEqual( 2, entities.Count );
		Assert.AreEqual( -2.5f, entities[0].Origin.Y );
		Assert.AreEqual( "a{b}", entities[1].ClassName );
		Assert.AreEqual( "", entities[1].Get( "missing" ) );
	}

	[TestMethod]
	public void MalformedMapsAreRefused()
	{
		Assert.ThrowsException<InvalidDataException>( () => new BspFile( new byte[2000] ) );
		Assert.ThrowsException<InvalidDataException>( () => BspEntity.ParseAll( "\"stray\"" ) );
	}

	[TestMethod]
	public void PathsCannotLeaveTheirFolder()
	{
		Assert.AreEqual( "maps/gm_construct.bsp", ContentPath.Clean( "maps\\GM_Construct.bsp" ) );

		foreach ( var path in new[] { "../a", "a/../b", "c:/a", "/a", "a//b", "", "a/..", "a\0b", "a/. /b" } )
		{
			Assert.ThrowsException<ArgumentException>( () => ContentPath.Clean( path ), path );
		}
	}
}
