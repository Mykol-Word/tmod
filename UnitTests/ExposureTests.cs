using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class ExposureTests
{
	[TestMethod]
	public void BrightScenesAreShownDarkerDownToTheMapsLimit()
	{
		var counts = Count( (0.1f, 90), (2, 10) );
		Assert.AreEqual( 0.5f, SourceExposure.FindTarget( counts, 1, 0.5f, 2 ) );
		Assert.AreEqual( 1, SourceExposure.FindTarget( counts, 1, 1, 10 ) );
	}

	[TestMethod]
	public void DarkScenesAreShownBrighterUpToTheMapsLimit()
	{
		var counts = Count( (0.01f, 100) );
		Assert.AreEqual( 2, SourceExposure.FindTarget( counts, 1, 0.5f, 2 ) );
		Assert.AreEqual( 60, SourceExposure.FindTarget( counts, 1, 0.5f, 100 ), 6 );
	}

	[TestMethod]
	public void ScenesThatAreNearlyRightStayAsTheyAre()
	{
		var counts = Count( (0.6f, 100) );
		Assert.AreEqual( 1, SourceExposure.FindTarget( counts, 1, 0.5f, 2 ) );
		Assert.AreEqual( 1.5f, SourceExposure.FindTarget( new uint[SourceExposure.STEPS], 1.5f, 0.5f, 2 ) );
	}

	// returns how many points have each brightness
	private static uint[] Count( params (float Brightness, uint Points)[] parts )
	{
		var counts = new uint[SourceExposure.STEPS];

		foreach ( var (brightness, points) in parts )
		{
			counts[(int)((MathF.Log2( brightness ) - SourceExposure.DARKEST) * SourceExposure.STEPS_PER_DOUBLING)] = points;
		}

		return counts;
	}
}
