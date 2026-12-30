using System;
using System.Numerics;

// lua's only container: a list for keys counting up from one, and a hash for the rest
public sealed class LuaTable
{
	private const int SMALLEST = 4;
	private const int NONE = -1;
	private const int MOST_BITS = 26;

	// set among the known events while the handler for missing keys is known
	private const uint INDEX_KNOWN = 1u << 31;

	private struct Node
	{
		public LuaValue Key;
		public LuaValue Value;
		public int Next;

		// the first node of the keys whose hash is this one's place, counting from one
		public int Bucket;
	}

	private LuaValue[] items = Array.Empty<LuaValue>();
	private int count;
	private Node[] nodes = Array.Empty<Node>();
	private int used;
	private uint known_events;
	private LuaValue index_handler;

	public LuaTable Meta { get; set; }

	// goes up whenever what a class has may have changed
	public static int ClassChanges { get; private set; }

	// tells the tables that are classes apart, or 0 for one that is not
	public int ClassId { get; private set; }

	// a key after which there may be none, as lua's # finds it
	public int Length => count;

	public LuaTable()
	{
	}

	// makes a table with room for some values
	public LuaTable( int list_size, int hash_size )
	{
		if ( list_size > 0 )
			items = new LuaValue[list_size];

		if ( hash_size > 0 )
			nodes = new Node[GetSize( hash_size )];
	}

	public LuaValue this[LuaValue key]
	{
		get => Get( key );
		set => Set( key, value );
	}

	// returns the value of a key without asking the metatable
	public LuaValue Get( in LuaValue key )
	{
		if ( key.IsNumber )
			return Get( key.Number );

		return key.Reference is LuaString text ? Get( text ) : Read( Find( key ) );
	}

	// returns the value of a string key without asking the metatable
	public LuaValue Get( LuaString key )
	{
		return Read( Find( key ) );
	}

	// returns the value of a string key like the above, given where it was found last, which saves looking for it if it still is there
	public LuaValue Get( LuaString key, ref ushort place )
	{
		var known = nodes;

		if ( place < known.Length && ReferenceEquals( known[place].Key.Reference, key ) )
			return known[place].Value;

		var node = Find( key );

		if ( node == NONE )
			return default;

		if ( node <= ushort.MaxValue )
			place = (ushort)node;

		return nodes[node].Value;
	}

	// changes the value of a string key without asking the metatable, given where it was found last
	public void Set( LuaString key, in LuaValue value, ref ushort place )
	{
		var known = nodes;

		if ( place >= known.Length || !ReferenceEquals( known[place].Key.Reference, key ) )
		{
			SetNode( key, value );
			var node = Find( key );

			if ( node is not NONE and <= ushort.MaxValue )
				place = (ushort)node;

			return;
		}

		known[place].Value = value;
		NoteChange();
	}

	// returns the value of a number key without asking the metatable
	public LuaValue Get( double key )
	{
		var index = (int)key;

		if ( index == key && (uint)(index - 1) < (uint)count )
			return items[index - 1];

		return used == 0 ? default : Read( Find( new LuaValue( key ) ) );
	}

	// changes the value of a key without asking the metatable, throwing if the key cannot be one
	public void Set( in LuaValue key, in LuaValue value )
	{
		if ( key.IsNumber )
		{
			Set( key.Number, value );
			return;
		}

		if ( key.IsNil )
			throw new LuaException( "table index is nil" );

		SetNode( key, value );
	}

	// changes the value of a number key without asking the metatable
	public void Set( double key, in LuaValue value )
	{
		var index = (int)key;

		if ( index == key && (uint)(index - 1) < (uint)count )
		{
			items[index - 1] = value;

			if ( index == count && value.IsNil )
				Shrink();
		}
		else if ( index == key && index == count + 1 )
		{
			if ( value.IsNil )
				Remove( Find( key ) );
			else
				Add( value );
		}
		else if ( double.IsNaN( key ) )
		{
			throw new LuaException( "table index is NaN" );
		}
		else
		{
			// both zeros are the same key
			SetNode( new LuaValue( key + 0.0 ), value );
		}
	}

	// puts a value after the last one of the list
	public void Add( in LuaValue value )
	{
		if ( count == items.Length )
			Array.Resize( ref items, Math.Max( SMALLEST, count * 2 ) );

		items[count++] = value;

		if ( used > 0 )
			TakeFromHash();
	}

	// puts a run of values in the list, where unlike elsewhere some may be nil
	public void SetList( int first, ReadOnlySpan<LuaValue> values )
	{
		var last = values.Length;

		while ( last > 0 && values[last - 1].IsNil )
		{
			last--;
		}

		if ( last == 0 )
			return;

		if ( items.Length < first + last - 1 )
			Array.Resize( ref items, Math.Max( first + last - 1, items.Length * 2 ) );

		values[..last].CopyTo( items.AsSpan( first - 1 ) );
		count = Math.Max( count, first + last - 1 );
	}

	// moves the values from one place in the list on by one, to make room
	public void Insert( int index, in LuaValue value )
	{
		Add( value );

		if ( index >= count || index < 1 )
			return;

		Array.Copy( items, index - 1, items, index, count - index );
		items[index - 1] = value;
	}

	// takes a value out of the list and closes the gap, returning it
	public LuaValue RemoveAt( int index )
	{
		var removed = items[index - 1];
		Array.Copy( items, index, items, index - 1, count - index );
		items[count - 1] = default;
		Shrink();
		return removed;
	}

	// returns the list part, which is only valid until the table changes
	public Span<LuaValue> GetList()
	{
		return items.AsSpan( 0, count );
	}

	// moves to the key after the given one, returning false after the last and throwing if the key is unknown
	public bool Next( ref LuaValue key, out LuaValue value )
	{
		var place = 0;
		return Next( ref key, out value, ref place );
	}

	// does the same, sooner if the key is where the last one was found
	public bool Next( ref LuaValue key, out LuaValue value, ref int place )
	{
		var at = FindPosition( key, place );

		for ( ; at < count; at++ )
		{
			if ( items[at].IsNil )
				continue;

			key = new LuaValue( at + 1 );
			value = items[at];
			return true;
		}

		for ( var i = Math.Max( 0, at - count ); i < used; i++ )
		{
			if ( nodes[i].Value.IsNil )
				continue;

			place = i;
			key = nodes[i].Key;
			value = nodes[i].Value;
			return true;
		}

		key = default;
		value = default;
		return false;
	}

	// returns where to look for what comes after a key, counting the list first, given where in the hash it may be
	private int FindPosition( in LuaValue key, int likely )
	{
		if ( key.IsNil )
			return 0;

		var index = GetIndex( key );

		if ( index > 0 && index <= count )
			return index;

		var node = (uint)likely < (uint)used && nodes[likely].Key.Equals( key ) ? likely : Find( key );

		if ( node != NONE )
			return count + node + 1;

		// the list may have shrunk while it was gone through
		if ( index > 0 && index <= items.Length )
			return count;

		throw new LuaException( "invalid key to 'next'" );
	}

	// returns what a metatable does for an event, or nil, remembering the events it has nothing for
	public LuaValue GetEvent( LuaEvent name )
	{
		var bit = 1u << (int)name;

		if ( (known_events & bit) != 0 )
			return default;

		var handler = Get( LuaEvents.GetName( name ) );

		if ( handler.IsNil )
			known_events |= bit;

		return handler;
	}

	// returns what a metatable does for keys that are missing, or nil, remembering the answer
	public ref readonly LuaValue GetIndexHandler()
	{
		if ( (known_events & INDEX_KNOWN) == 0 )
		{
			index_handler = Get( LuaEvents.GetName( LuaEvent.Index ) );
			known_events |= INDEX_KNOWN;
		}

		return ref index_handler;
	}

	// makes this one of the tables whose changes are counted
	public void BecomeClass()
	{
		if ( ClassId == 0 )
			ClassId = ++ClassChanges;
	}

	// forgets what was known about the string keys
	private void NoteChange()
	{
		known_events = 0;

		if ( ClassId != 0 )
			ClassChanges++;
	}

	// changes the value of a key that is not in the list
	private void SetNode( in LuaValue key, in LuaValue value )
	{
		var node = Find( key );

		if ( node != NONE )
		{
			nodes[node].Value = value;
			NoteChange();
			return;
		}

		if ( value.IsNil )
			return;

		NoteChange();

		if ( used == nodes.Length )
		{
			Rebuild();

			// the list may have grown up to the key
			if ( key.IsNumber )
			{
				Set( key.Number, value );
				return;
			}
		}

		Link( key, value );
	}

	private void Link( in LuaValue key, in LuaValue value )
	{
		ref var bucket = ref nodes[key.GetHashCode() & (nodes.Length - 1)].Bucket;
		ref var node = ref nodes[used];
		node.Key = key.ToKey();
		node.Value = value;
		node.Next = bucket - 1;
		bucket = ++used;
	}

	// returns where in the hash a key is, or none
	private int Find( in LuaValue key )
	{
		if ( nodes.Length == 0 )
			return NONE;

		var known = nodes;
		var hash = key.GetHashCode();

		for ( var i = known[hash & (known.Length - 1)].Bucket - 1; (uint)i < (uint)known.Length; i = known[i].Next )
		{
			if ( known[i].Key.IsKeyFor( key, hash ) )
				return i;
		}

		return NONE;
	}

	// returns where a text key is kept, or none
	private int Find( LuaString key )
	{
		var known = nodes;

		if ( known.Length == 0 )
			return NONE;

		var hash = key.GetHashCode();

		for ( var i = known[hash & (known.Length - 1)].Bucket - 1; (uint)i < (uint)known.Length; i = known[i].Next )
		{
			ref readonly var other = ref known[i].Key;

			// what is not the same text is seldom read, as its hash is beside it
			if ( ReferenceEquals( other.Reference, key ) || (other.Number == hash && other.IsText( key )) )
				return i;
		}

		return NONE;
	}

	private LuaValue Read( int node )
	{
		return node == NONE ? default : nodes[node].Value;
	}

	// forgets a key of the hash, which stays as a gap until the hash is rebuilt
	private void Remove( int node )
	{
		if ( node == NONE )
			return;

		nodes[node].Key = default;
		nodes[node].Value = default;
	}

	private static int GetSize( int wanted )
	{
		var size = 1;

		while ( size < wanted )
		{
			size *= 2;
		}

		return size;
	}

	// makes room in the hash, dropping its gaps and moving keys to the list if they would fill over half of it
	private void Rebuild()
	{
		var list_size = FindListSize( out var live );
		var old = nodes;
		var old_used = used;
		nodes = new Node[GetSize( live * 3 / 2 + 1 )];
		used = 0;

		if ( items.Length < list_size )
			Array.Resize( ref items, list_size );

		for ( var i = 0; i < old_used; i++ )
		{
			ref var node = ref old[i];

			if ( node.Value.IsNil )
				continue;

			var index = GetIndex( node.Key );

			if ( index > 0 && index <= list_size )
			{
				items[index - 1] = node.Value;
				count = Math.Max( count, index );
			}
			else
			{
				Link( node.Key, node.Value );
			}
		}

		if ( used > 0 )
			TakeFromHash();
	}

	// returns the largest power of two the list and hash together have over half the keys up to, or zero if that adds nothing
	private int FindListSize( out int live )
	{
		Span<int> sizes = stackalloc int[MOST_BITS + 1];
		sizes.Clear();
		live = 0;

		for ( var i = 0; i < used; i++ )
		{
			if ( nodes[i].Value.IsNil )
				continue;

			live++;
			var index = GetIndex( nodes[i].Key );

			if ( index > 0 && index <= 1 << MOST_BITS )
				sizes[BitOperations.Log2( (uint)index * 2 - 1 )]++;
		}

		var total = 0;
		var best = 0;

		for ( var bits = 0; bits <= MOST_BITS; bits++ )
		{
			total += sizes[bits];

			if ( sizes[bits] > 0 && total + Math.Min( count, 1 << bits ) > (1 << bits) / 2 )
				best = 1 << bits;
		}

		return best;
	}

	// returns a key as a whole number, or zero if it is not one
	private static int GetIndex( in LuaValue key )
	{
		return key.IsNumber && key.Number == (int)key.Number ? (int)key.Number : 0;
	}

	// moves keys that now continue the list out of the hash
	private void TakeFromHash()
	{
		while ( true )
		{
			var node = Find( new LuaValue( count + 1 ) );

			if ( node == NONE )
				return;

			var value = nodes[node].Value;
			Remove( node );

			if ( value.IsNil )
				return;

			if ( count == items.Length )
				Array.Resize( ref items, Math.Max( SMALLEST, count * 2 ) );

			items[count++] = value;
		}
	}

	// ends the list at its last value
	private void Shrink()
	{
		while ( count > 0 && items[count - 1].IsNil )
		{
			count--;
		}
	}
}
