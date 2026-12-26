using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class WeaponWatchTests
{
	private static readonly WeaponState FULL = new( 6, 30, 0, 10, 10, false, true );
	private static readonly WeaponKeys NONE = default;
	private static readonly WeaponKeys PRESSED = new( true, true, false, false );

	[TestMethod]
	public void ShotsAndReloadsAreTold()
	{
		Check( FULL, FULL with { Clip = 5, NextPrimary = 11 }, NONE, WeaponAct.Shot );
		Check( FULL, FULL with { Clip = 2, NextPrimary = 11 }, NONE, WeaponAct.Shot );
		Check( FULL, FULL with { Clip = 4, NextPrimary = 11, NeedsPump = true }, NONE, WeaponAct.Double );
		Check( FULL with { NeedsPump = true }, FULL with { NextPrimary = 11 }, NONE, WeaponAct.Pump );
		Check( FULL with { Clip = 0 }, FULL with { Clip = 1, NextPrimary = 11 }, NONE, WeaponAct.Load );
		Check( FULL with { Clip = 0 }, FULL with { Clip = 0, NextPrimary = 11 }, NONE, WeaponAct.Reload );
		Check( FULL, FULL with { NextPrimary = 11 }, NONE with { HasReloaded = true }, WeaponAct.Reload );
		Check( FULL, FULL with { NextPrimary = 11 }, NONE );
		Check( FULL, FULL with { Clip = 5, NextPrimary = 9 }, NONE );
		Check( FULL with { Clip = -1, NextPrimary = 1e38 }, FULL with { Clip = -1, Reserve = 29 }, NONE, WeaponAct.Shot );
	}

	[TestMethod]
	public void SecondAttacksAreTold()
	{
		var loaded = FULL with { Secondary = 2 };
		Check( loaded, loaded with { Secondary = 1, NextPrimary = 11 }, NONE, WeaponAct.Double );
		Check( loaded, loaded with { NextPrimary = 11 }, NONE with { IsAltAttacking = true }, WeaponAct.Charge );
	}

	[TestMethod]
	public void WhatNeedsNoAmmoMayMiss()
	{
		var melee = new WeaponState( -1, 0, 0, 10, 10, false, false );
		Check( melee, melee with { NextPrimary = 11, NextSecondary = 11 }, NONE with { IsAttacking = true }, WeaponAct.Shot );
		Check( melee, melee with { NextPrimary = 11 }, NONE with { IsAttacking = true }, WeaponAct.Dry );
		Check( melee, melee with { NextPrimary = 11, NextSecondary = 11 }, NONE );
	}

	[TestMethod]
	public void ForeseenShotsAreShownOnce()
	{
		var watch = new WeaponWatch();
		watch.Start( FULL );
		CollectionAssert.AreEqual( new[] { WeaponAct.Shot }, watch.Follow( FULL, PRESSED, 0, 20, true ).ToList() );
		Assert.IsTrue( watch.IsForeseen );
		Assert.AreEqual( 0, watch.Follow( FULL with { Clip = 5, NextPrimary = 21 }, NONE, 0.1, 20.1, true ).Count );
		CollectionAssert.AreEqual( new[] { WeaponAct.Shot }, watch.Follow( FULL with { Clip = 4, NextPrimary = 22 }, NONE, 0.2, 21.1, true ).ToList() );
		Assert.IsFalse( watch.IsForeseen );
	}

	[TestMethod]
	public void EmptyGunsClick()
	{
		var watch = new WeaponWatch();
		var empty = FULL with { Clip = 0, Reserve = 0 };
		watch.Start( empty );
		CollectionAssert.AreEqual( new[] { WeaponAct.Dry }, watch.Follow( empty, PRESSED, 0, 20, true ).ToList() );
		Assert.AreEqual( 0, watch.Follow( empty, PRESSED, 0, 5, true ).Count );
	}

	private static void Check( WeaponState before, WeaponState after, WeaponKeys keys, params WeaponAct[] expected )
	{
		var watch = new WeaponWatch();
		watch.Start( before );
		CollectionAssert.AreEqual( expected, watch.Follow( after, keys, 5, 0, false ).ToList() );
	}
}
