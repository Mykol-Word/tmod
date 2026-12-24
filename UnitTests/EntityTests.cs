using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class EntityTests
{
	private static readonly ClassLayout LAYOUT = ClassLayout.Parse( ClassTables.TEXT );

	[TestMethod]
	public void EveryClassKeepsItsNumber()
	{
		for ( var i = 0; i < LAYOUT.Classes.Count; i++ )
		{
			Assert.AreEqual( i, LAYOUT.Classes[i].Id );
		}
	}

	[TestMethod]
	public void PlayersHaveWhatTheGameShows()
	{
		var player = LAYOUT.Classes.Single( type => type.Name == "CGMOD_Player" );

		foreach ( var name in new[] { "m_vecOrigin", "m_iHealth", "m_lifeState", "m_hActiveWeapon", "m_hMyWeapons.000", "m_iAmmo.001", "m_hVehicle", "m_iFOV" } )
		{
			Assert.IsTrue( player.FindSlot( name ) >= 0, name );
		}

		Assert.AreEqual( -1, player.FindSlot( "m_nothing" ) );
	}

	[TestMethod]
	public void FrequentPropertiesComeFirst()
	{
		foreach ( var type in LAYOUT.Classes )
		{
			var frequent = type.Properties.TakeWhile( property => property.Has( PropertyFlags.ChangesOften ) ).Count();
			Assert.IsFalse( type.Properties.Skip( frequent ).Any( property => property.Has( PropertyFlags.ChangesOften ) ), type.Name );
		}
	}

	[TestMethod]
	public void ScaledFloatsFillTheirRange()
	{
		var property = new EntityProperty { Type = PropertyType.Float, Bits = 8, Low = -10, High = 10 };
		Assert.AreEqual( -10f, Read( property, writer => writer.WriteBits( 0, 8 ) ).Float );
		Assert.AreEqual( 10f, Read( property, writer => writer.WriteBits( 255, 8 ) ).Float );
	}

	[TestMethod]
	public void EventsOfOneClassOnlySendWhatChanged()
	{
		var type = LAYOUT.Classes.Single( type => type.Name == "CTEHL2MPFireBullets" );
		var player = type.Properties.ToList().FindIndex( property => property.Name == "m_iPlayer" );
		var body = new BitWriter();

		// no delay, a class numbered from 1, then one property
		body.WriteBit( false );
		body.WriteBit( true );
		body.WriteBits( (uint)type.Id + 1, LAYOUT.IdBits );
		body.WriteBit( true );
		body.WriteBits( 0, 2 );
		body.WriteBits( (uint)player, 4 );
		body.WriteBits( 5, type.Properties[player].Bits );
		body.WriteBit( false );

		// no delay, the same class and nothing changed
		body.WriteBits( 0, 3 );

		var writer = new BitWriter();
		writer.WriteByte( 2 );
		writer.WriteVarInt( (uint)body.ToArray().Length * 8 );
		writer.WriteBitsFrom( body );
		writer.WriteInt( 0 );

		var events = WorldEvents.Read( new BitReader( writer.ToArray() ) );
		Assert.AreEqual( 2, events.Count );
		Assert.IsTrue( events.All( shot => shot.Class.Name == type.Name && shot.GetInt( "m_iPlayer" ) == 5 ) );
	}

	[TestMethod]
	public void TimesKeepTheirPrecision()
	{
		var property = new EntityProperty { Type = PropertyType.VectorXY, Flags = PropertyFlags.NoScale };
		var bits = BitConverter.DoubleToUInt64Bits( 2990.9549331469 );

		Assert.AreEqual( 2990.9549331469, Read( property, writer =>
		{
			writer.WriteBits( (uint)bits, 32 );
			writer.WriteBits( (uint)(bits >> 32), 32 );
		} ).Time );
	}

	[TestMethod]
	public void VariableIntegersKeepTheirSign()
	{
		var property = new EntityProperty { Type = PropertyType.Int, Flags = PropertyFlags.VarInt };
		Assert.AreEqual( -3, Read( property, writer => writer.WriteVarInt( 5 ) ).Int );
		Assert.AreEqual( 3, Read( property, writer => writer.WriteVarInt( 6 ) ).Int );
	}

	[TestMethod]
	public void CoordinatesKeepTheirFraction()
	{
		var property = new EntityProperty { Type = PropertyType.Float, Flags = PropertyFlags.Coord };

		var value = Read( property, writer =>
		{
			writer.WriteBits( 0b111, 3 );
			writer.WriteBits( 99, 14 );
			writer.WriteBits( 16, 5 );
		} );

		Assert.AreEqual( -100.5f, value.Float );
	}

	[TestMethod]
	public void HandlesSplitIntoIndexAndSerial()
	{
		var entity = new Entity( 5, 9, LAYOUT.Classes[0] );
		Assert.AreEqual( 5, Entity.GetIndex( entity.GetHandle() ) );
		Assert.AreEqual( 9, Entity.GetSerial( entity.GetHandle() ) );
		Assert.IsTrue( Entity.GetIndex( Entity.NO_HANDLE ) < 0 );
	}

	// returns the value read back from what the action writes
	private static PropertyValue Read( EntityProperty property, System.Action<BitWriter> write )
	{
		var writer = new BitWriter();
		write( writer );
		return PropertyReader.Read( property, new BitReader( writer.ToArray() ), default );
	}
}
