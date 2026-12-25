using System;
using System.IO;

// the engine's events, like a player connecting, which servers only send to clients that listen to them
public sealed class GameEvents
{
	public const int MAX_EVENTS = 512;

	private const int ID_BITS = 9;
	private const int TYPE_BITS = 3;
	private const int STRING = 1;
	private const int FLOAT = 2;
	private const int LONG = 3;
	private const int SHORT = 4;
	private const int BYTE = 5;
	private const int BOOL = 6;

	private readonly Dictionary<int, (string Name, List<(string Name, int Type)> Fields)> known = new();
	private readonly HashSet<string> wanted = new();

	// raised with the name and values of each one that arrives
	public event Action<string, IReadOnlyDictionary<string, object>> OnEvent;

	// raised when the server has to be told what is listened to
	public event Action OnChanged;

	// asks for the events of a name, returning false if the server has none
	public bool Listen( string name )
	{
		if ( wanted.Add( name ) && known.Count > 0 )
			OnChanged?.Invoke();

		return known.Values.Any( description => description.Name == name );
	}

	// forgets everything about the server's last map
	public void Clear()
	{
		known.Clear();
		wanted.Clear();
	}

	// takes in what events the server has
	public void ReadList( BitReader reader, int count )
	{
		known.Clear();

		for ( var i = 0; i < count; i++ )
		{
			var id = (int)reader.ReadBits( ID_BITS );
			var name = reader.ReadString();
			var fields = new List<(string, int)>();

			for ( var type = (int)reader.ReadBits( TYPE_BITS ); type != 0; type = (int)reader.ReadBits( TYPE_BITS ) )
			{
				fields.Add( (reader.ReadString(), type) );
			}

			known[id] = (name, fields);
		}

		if ( wanted.Count > 0 )
			OnChanged?.Invoke();
	}

	// takes in one event
	public void Read( BitReader reader )
	{
		var id = (int)reader.ReadBits( ID_BITS );

		if ( !known.TryGetValue( id, out var description ) )
			throw new InvalidDataException( $"event {id} was never described" );

		var values = new Dictionary<string, object>();

		foreach ( var (name, type) in description.Fields )
		{
			values[name] = type switch
			{
				STRING => reader.ReadString(),
				FLOAT => (double)reader.ReadFloat(),
				LONG => (double)reader.ReadInt(),
				SHORT => (double)(short)reader.ReadUShort(),
				BYTE => (double)reader.ReadByte(),
				BOOL => reader.ReadBit(),
				_ => throw new InvalidDataException( $"{description.Name} has a value of the unknown type {type}" )
			};
		}

		OnEvent?.Invoke( description.Name, values );
	}

	// writes one bit for each event, set if it is listened to
	public void WriteWanted( BitWriter writer )
	{
		for ( var id = 0; id < MAX_EVENTS; id++ )
		{
			writer.WriteBit( known.TryGetValue( id, out var description ) && wanted.Contains( description.Name ) );
		}
	}
}
