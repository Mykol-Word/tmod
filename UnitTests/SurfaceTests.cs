using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class SurfaceTests
{
	[TestMethod]
	public void SurfacesAreFoundByNumberAndName()
	{
		var surfaces = new Surfaces( "name material bulletImpactSound stepLeftSound stepRightSound\r\ndefault 67 default.bulletimpact a b\r\nmetal 77 - c d\r\n" );
		Assert.AreEqual( 2, surfaces.Count );
		Assert.AreEqual( "metal", surfaces[1].Name );
		Assert.AreEqual( 1, surfaces.Find( "Metal" ).Index );
		Assert.AreEqual( "", surfaces.Find( "metal" ).Bullet );
		Assert.AreEqual( "d", surfaces[1].GetStep( true ) );
		Assert.IsNull( surfaces.Find( "nothing" ) );
		Assert.IsNull( surfaces[2] );
	}
}
