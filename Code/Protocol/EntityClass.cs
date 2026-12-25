using System;

// a kind of networked entity, with its properties in the order the server numbers them
public sealed class EntityClass
{
	private readonly Dictionary<string, int> slots = new();
	private readonly int[] property_slots;

	public IReadOnlyCollection<string> Names => slots.Keys;

	public int Id { get; }
	public string Name { get; }
	public IReadOnlyList<EntityProperty> Properties { get; }
	public int SlotCount => slots.Count;

	public EntityClass( int id, string name, List<(string Name, EntityProperty Property)> properties )
	{
		Id = id;
		Name = name;
		Properties = properties.Select( entry => entry.Property ).ToList();
		property_slots = new int[properties.Count];

		// a property sent differently to different players appears twice, and both fill the same slot
		for ( var i = 0; i < properties.Count; i++ )
		{
			if ( !slots.TryGetValue( properties[i].Name, out var slot ) )
				slots[properties[i].Name] = slot = slots.Count;

			property_slots[i] = slot;
		}
	}

	// returns where a numbered property's value is kept
	public int GetSlot( int property )
	{
		return property_slots[property];
	}

	// returns what a named property is like, or null if the class has no such property
	public EntityProperty FindProperty( string name )
	{
		return slots.TryGetValue( name, out var slot ) ? Properties[Array.IndexOf( property_slots, slot )] : null;
	}

	// returns where a named property's value is kept, or -1 if the class has no such property
	public int FindSlot( string name )
	{
		return slots.GetValueOrDefault( name, -1 );
	}
}
