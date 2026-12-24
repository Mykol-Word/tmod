using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class LuaTextTests
{
	[TestMethod]
	public void FieldsAreFoundQuotedOrPlain()
	{
		const string SOURCE = "SWEP.PrintName = \"Some Gun\"\n\tSWEP.Slot = 3 -- fourth\n";
		Assert.AreEqual( "Some Gun", LuaText.GetField( SOURCE, "SWEP", "PrintName", "" ) );
		Assert.AreEqual( "3", LuaText.GetField( SOURCE, "SWEP", "Slot", "0" ) );
		Assert.AreEqual( "none", LuaText.GetField( SOURCE, "SWEP", "Category", "none" ) );
	}

	[TestMethod]
	public void ClassNamesComeFromFilesAndFolders()
	{
		Assert.AreEqual( "gun", LuaText.GetClassName( "lua/weapons/gun.lua", "weapons" ) );
		Assert.AreEqual( "gun", LuaText.GetClassName( "lua/weapons/gun/shared.lua", "weapons" ) );
		Assert.AreEqual( "", LuaText.GetClassName( "lua/entities/gun/shared.lua", "weapons" ) );
	}
}
