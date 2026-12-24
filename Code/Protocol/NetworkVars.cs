using System;
using System.IO;

// values the server's lua gives entities, or everyone, by name
public sealed class NetworkVars
{
	// the handle values that belong to no entity are sent with
	public const int GLOBAL = 0x7fffff;

	private const int BOOL = 1;
	private const int NUMBER = 3;
	private const int STRING = 4;
	private const int ENTITY = 9;
	private const int VECTOR = 10;
	private const int ANGLE = 11;

	private readonly Dictionary<(int Handle, string Name), object> values = new();

	// raised with the handle, name, old and new value of each one that arrives
	public event Action<int, string, object, object> OnChanged;

	// takes in one value, throwing if its type is unknown
	public void Read( BitReader reader )
	{
		var handle = reader.ReadInt();
		var type = reader.ReadByte();
		var name = reader.ReadString();

		var old = values.GetValueOrDefault( (handle, name) );
		var value = values[(handle, name)] = type switch
		{
			BOOL => reader.ReadByte() != 0,
			NUMBER => reader.ReadFloat(),
			STRING => reader.ReadString(),
			ENTITY => reader.ReadInt(),
			VECTOR or ANGLE => PropertyReader.ReadPosition( reader ),
			_ => throw new InvalidDataException( $"{name} has the unknown type {type}" )
		};
		OnChanged?.Invoke( handle, name, old, value );
	}

	// returns a value, or the fallback if it was never set or is of another type
	public T Get<T>( int handle, string name, T fallback = default )
	{
		return values.TryGetValue( (handle, name), out var value ) && value is T typed ? typed : fallback;
	}

	// returns every value of an entity by name
	public IEnumerable<KeyValuePair<string, object>> GetAll( int handle )
	{
		return values.Where( pair => pair.Key.Handle == handle ).Select( pair => KeyValuePair.Create( pair.Key.Name, pair.Value ) );
	}

	// forgets the values of an entity that is gone
	public void Remove( int handle )
	{
		foreach ( var key in values.Keys.Where( key => key.Handle == handle ).ToList() )
		{
			values.Remove( key );
		}
	}
}
