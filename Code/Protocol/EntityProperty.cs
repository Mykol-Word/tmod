using System;

public enum PropertyType
{
	Int = 0,
	Float = 1,
	Vector = 2,
	VectorXY = 3,
	String = 4,
	Array = 5,
	Table = 6,
	GmodTable = 7
}

[Flags]
public enum PropertyFlags
{
	Unsigned = 1 << 0,
	Coord = 1 << 1,
	NoScale = 1 << 2,
	Normal = 1 << 5,
	Exclude = 1 << 6,
	InsideArray = 1 << 8,
	ChangesOften = 1 << 10,
	Collapsible = 1 << 12,
	CoordMP = 1 << 13,
	CoordMPLowPrecision = 1 << 14,
	CoordMPIntegral = 1 << 15,

	// integers have no use for the normal flag, so it means variable length there
	VarInt = Normal
}

// how one property of an entity class is sent
public sealed class EntityProperty
{
	public string Name { get; init; }
	public PropertyType Type { get; init; }
	public int Bits { get; init; }
	public float Low { get; init; }
	public float High { get; init; }
	public int Elements { get; init; }
	public PropertyFlags Flags { get; init; }

	// the table this one holds, or the one an exclusion applies to
	public string TableName { get; init; }

	// how each element is sent, for arrays
	public EntityProperty Element { get; init; }

	// returns true if any of these flags are set
	public bool Has( PropertyFlags flags )
	{
		return (Flags & flags) != 0;
	}
}
