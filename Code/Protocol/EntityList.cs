using System;
using System.Collections;
using System.IO;

// every entity the server has told this client about, updated by its snapshots
public sealed class EntityList
{
	public const int MAX_ENTITIES = 1 << INDEX_BITS;

	private const int INDEX_BITS = 13;
	private const int SERIAL_BITS = 10;
	private const int LENGTH_BITS = 24;
	private const int NO_TICK = -1;
	private const int MAX_FRAMES = 256;

	private static readonly Lazy<ClassLayout> LAYOUT = new( () => ClassLayout.Parse( ClassTables.TEXT ) );

	private readonly Entity[] entities = new Entity[MAX_ENTITIES];

	// the same without gaps, made anew once it is asked for after one appeared or went
	private Entity[] present;
	private readonly Dictionary<int, BitArray> frames = new();
	private readonly Dictionary<int, Entity>[] baselines = { new(), new() };
	private readonly Dictionary<int, Entity> class_baselines = new();

	// the last snapshot taken in, or -1 if the next must be complete
	public int Tick { get; private set; } = NO_TICK;

	// every entity there is right now, in a list that stays as it is while they come and go
	public IReadOnlyList<Entity> All => present ??= entities.Where( entity => entity is not null ).ToArray();

	// raised with the snapshot tick and the set of baselines to use from now on
	public event Action<int, int> OnBaseline;

	// raised after an entity is created or removed
	public event Action<Entity> OnCreated;
	public event Action<Entity> OnRemoved;

	// returns the entity with this index, or null
	public Entity Find( int index )
	{
		return index >= 0 && index < MAX_ENTITIES ? entities[index] : null;
	}

	// returns the entity a handle points at, or null if it is gone
	public Entity FindHandle( int handle )
	{
		var entity = Find( Entity.GetIndex( handle ) );
		return entity is not null && entity.Serial == Entity.GetSerial( handle ) ? entity : null;
	}

	// forgets everything, ready for another map
	public void Clear()
	{
		for ( var i = 0; i < MAX_ENTITIES; i++ )
		{
			Remove( i );
		}

		frames.Clear();
		class_baselines.Clear();
		baselines[0].Clear();
		baselines[1].Clear();
		Tick = NO_TICK;
	}

	// takes in a snapshot, where the class table holds the starting values of each class
	public void Read( BitReader reader, int tick, StringTable class_table )
	{
		reader.Skip( INDEX_BITS );
		var is_delta = reader.ReadBit();
		var from = is_delta ? reader.ReadInt() : NO_TICK;
		var baseline = (int)reader.ReadBits( 1 );
		var count = (int)reader.ReadBits( INDEX_BITS );
		var length = (int)reader.ReadBits( LENGTH_BITS );
		var updates_baseline = reader.ReadBit();
		var body = new BitReader( reader.ReadPacked( length ) );
		var seen = new BitArray( MAX_ENTITIES );

		if ( is_delta )
		{
			if ( !frames.TryGetValue( from, out var old ) )
			{
				// asking from nothing makes the server send everything again
				Tick = NO_TICK;
				return;
			}

			seen = new BitArray( old );
		}

		if ( updates_baseline )
		{
			baselines[1 - baseline].Clear();

			foreach ( var (index, entity) in baselines[baseline] )
			{
				baselines[1 - baseline][index] = entity;
			}

			OnBaseline?.Invoke( tick, baseline );
		}

		ReadUpdates( body, count, seen, baseline, is_delta, updates_baseline, class_table );

		// what a complete snapshot tells of again stays the same entity, as scripts may have kept it
		for ( var i = 0; !is_delta && i < MAX_ENTITIES; i++ )
		{
			if ( !seen[i] )
				Remove( i );
		}

		while ( is_delta && body.ReadBit() )
		{
			var index = (int)body.ReadBits( INDEX_BITS );
			seen[index] = false;
			Remove( index );
		}

		foreach ( var entity in All )
		{
			entity.SetVisible( seen[entity.Index] );
		}

		foreach ( var old in frames.Keys.Where( old => old < from || old < tick - MAX_FRAMES ).ToList() )
		{
			frames.Remove( old );
		}

		frames[tick] = seen;
		Tick = tick;
	}

	// reads the entities that changed
	private void ReadUpdates( BitReader reader, int count, BitArray seen, int baseline, bool is_delta, bool updates_baseline, StringTable class_table )
	{
		var index = -1;

		for ( var i = 0; i < count; i++ )
		{
			index += 1 + (int)ReadVariable( reader );

			if ( index >= MAX_ENTITIES )
				throw new InvalidDataException( $"entity {index} does not fit" );

			// leaving sight, and then whether it is gone for good
			if ( reader.ReadBit() )
			{
				seen[index] = false;

				if ( reader.ReadBit() )
					Remove( index );

				continue;
			}

			if ( reader.ReadBit() )
			{
				Enter( reader, index, is_delta ? baselines[baseline] : null, updates_baseline ? baselines[1 - baseline] : null, class_table );
				seen[index] = true;
				continue;
			}

			if ( entities[index] is not { } entity )
				throw new InvalidDataException( $"update for missing entity {index}" );

			ReadProperties( reader, entity );
		}
	}

	// reads an entity that came into sight, on top of its starting values
	private void Enter( BitReader reader, int index, Dictionary<int, Entity> baseline, Dictionary<int, Entity> new_baseline, StringTable class_table )
	{
		var type = ReadClass( reader, 0 );
		var serial = (int)reader.ReadBits( SERIAL_BITS );

		if ( entities[index] is { } old && (old.Serial != serial || old.Class != type) )
			Remove( index );

		var start = baseline?.GetValueOrDefault( index );

		if ( start is null || start.Class != type )
			start = GetClassBaseline( type, class_table );

		var is_new = entities[index] is null;
		var entity = entities[index] ??= new Entity( index, serial, type );
		present = is_new ? null : present;
		entity.Values = start.Values.ToArray();
		entity.Touch();
		ReadProperties( reader, entity );

		if ( new_baseline is not null )
			new_baseline[index] = new Entity( index, serial, type ) { Values = entity.Values.ToArray() };

		if ( is_new )
			OnCreated?.Invoke( entity );
	}

	// returns the values every entity of a class starts from
	private Entity GetClassBaseline( EntityClass type, StringTable class_table )
	{
		if ( class_baselines.TryGetValue( type.Id, out var known ) )
			return known;

		var data = class_table.Entries.FirstOrDefault( entry => entry.Name == type.Id.ToString() )?.Data
			?? throw new InvalidDataException( $"no starting values for {type.Name}" );
		var baseline = new Entity( 0, 0, type );
		ReadProperties( new BitReader( data ), baseline );
		class_baselines[type.Id] = baseline;
		return baseline;
	}

	// returns the class a message names, whose numbers start from first
	public static EntityClass ReadClass( BitReader reader, int first )
	{
		var id = (int)reader.ReadBits( LAYOUT.Value.IdBits ) - first;

		if ( id < 0 || id >= LAYOUT.Value.Classes.Count )
			throw new InvalidDataException( $"entity class {id} does not exist" );

		return LAYOUT.Value.Classes[id];
	}

	// reads the properties that changed on an entity
	public static void ReadProperties( BitReader reader, Entity entity )
	{
		var index = -1;
		entity.Touch();

		while ( reader.ReadBit() )
		{
			index += 1 + (int)ReadVariable( reader );

			if ( index >= entity.Class.Properties.Count )
				throw new InvalidDataException( $"property {index} of {entity.Class.Name}, which has {entity.Class.Properties.Count}" );

			var slot = entity.Class.GetSlot( index );
			entity.Values[slot] = PropertyReader.Read( entity.Class.Properties[index], reader, entity.Values[slot] );
		}
	}

	// returns a number stored in 4, 8, 12 or 32 bits
	private static uint ReadVariable( BitReader reader )
	{
		return reader.ReadBits( 2 ) switch
		{
			0 => reader.ReadBits( 4 ),
			1 => reader.ReadBits( 8 ),
			2 => reader.ReadBits( 12 ),
			_ => reader.ReadBits( 32 )
		};
	}

	// removes an entity if it exists
	private void Remove( int index )
	{
		if ( entities[index] is not { } entity )
			return;

		entities[index] = null;
		present = null;
		OnRemoved?.Invoke( entity );
	}
}
