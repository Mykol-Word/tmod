using Vector = System.Numerics.Vector3;

// something in the world that the server keeps this client informed about
public sealed class Entity
{
	// a handle holds an entity's index and then its serial number, and this one points at nothing
	public const int NO_HANDLE = (1 << 23) - 1;

	private const int INDEX_BITS = 13;

	public int Index { get; }
	public int Serial { get; }
	public EntityClass Class { get; }
	public PropertyValue[] Values { get; set; }

	// goes up whenever the server says something new about this entity
	public int Version { get; private set; }

	// false while the server is not sending this entity, usually because it is out of sight
	public bool IsVisible { get; private set; } = true;

	public Entity( int index, int serial, EntityClass type )
	{
		Index = index;
		Serial = serial;
		Class = type;
		Values = new PropertyValue[type.SlotCount];
	}

	// notes that the server changed some of the values
	public void Touch()
	{
		Version++;
	}

	// notes whether the server is sending this entity
	public void SetVisible( bool is_visible )
	{
		if ( IsVisible == is_visible )
			return;

		IsVisible = is_visible;
		Touch();
	}

	// returns the handle that points at this entity
	public int GetHandle()
	{
		return Serial << INDEX_BITS | Index;
	}

	// returns the entity index in a handle, or -1 if it points at nothing
	public static int GetIndex( int handle )
	{
		return handle == NO_HANDLE ? -1 : handle & (1 << INDEX_BITS) - 1;
	}

	// returns the serial number in a handle
	public static int GetSerial( int handle )
	{
		return handle >> INDEX_BITS;
	}

	// returns a property's value, zero if this class does not have it
	public PropertyValue Get( string name )
	{
		var slot = Class.FindSlot( name );
		return slot < 0 ? default : Values[slot];
	}

	public int GetInt( string name )
	{
		return Get( name ).Int;
	}

	public float GetFloat( string name )
	{
		return Get( name ).Float;
	}

	public double GetTime( string name )
	{
		return Get( name ).Time;
	}

	public Vector GetVector( string name )
	{
		return Get( name ).Vector;
	}
}
