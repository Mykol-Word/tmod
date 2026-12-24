// the kinds of value lua can network on an entity by name
public enum GmodValueType
{
	None,
	Float,
	Int,
	Bool,
	Vector,
	Angle,
	Entity,
	String
}

// a value lua networked on an entity
public readonly record struct GmodValue( GmodValueType Type, PropertyValue Value );
