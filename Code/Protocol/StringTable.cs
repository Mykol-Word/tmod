using System;
using System.IO;
using System.Numerics;

// a numbered list of names with optional data that the server keeps in sync with clients
public sealed class StringTable
{
	private const int HISTORY = 32;
	private const int INDEX_BITS = 5;
	private const int PREFIX_BITS = 5;
	private const int DATA_SIZE_BITS = 19;

	public sealed class Entry
	{
		public string Name { get; init; }
		public byte[] Data { get; set; }
	}

	private readonly List<Entry> entries = new();

	// source looks names up in any case, and some servers write them all in small letters
	private readonly Dictionary<string, int> places = new( StringComparer.OrdinalIgnoreCase );
	private readonly int max_entries;
	private readonly int fixed_data_bits;

	public string Name { get; }
	public IReadOnlyList<Entry> Entries => entries;

	public StringTable( string name, int max_entries, int fixed_data_bits )
	{
		Name = name;
		this.max_entries = max_entries;
		this.fixed_data_bits = fixed_data_bits;
	}

	// applies new and changed entries, throwing if they are malformed
	public void Update( BitReader reader, int count )
	{
		var history = new List<string>();
		var index = -1;

		for ( var i = 0; i < count; i++ )
		{
			index = reader.ReadBit() ? index + 1 : (int)reader.ReadBits( BitOperations.Log2( (uint)max_entries ) );

			if ( index > entries.Count || index >= max_entries )
				throw new InvalidDataException( $"entry {index} of table {Name}, which has {entries.Count}" );

			var name = reader.ReadBit() ? ReadName( reader, history ) : null;
			var data = reader.ReadBit() ? ReadData( reader ) : null;

			if ( index == entries.Count )
			{
				entries.Add( new Entry { Name = name ?? "", Data = data } );
				places.TryAdd( name ?? "", index );
			}
			else if ( data is not null )
				entries[index].Data = data;

			if ( history.Count == HISTORY )
				history.RemoveAt( 0 );

			history.Add( entries[index].Name );
		}
	}

	// returns the number of the first entry with a name in any case, or 0
	public int Find( string name )
	{
		return places.GetValueOrDefault( name );
	}

	// returns a name, which may reuse the start of a recent one
	private static string ReadName( BitReader reader, List<string> history )
	{
		if ( !reader.ReadBit() )
			return reader.ReadString();

		var index = (int)reader.ReadBits( INDEX_BITS );
		var length = (int)reader.ReadBits( PREFIX_BITS );

		if ( index >= history.Count || length > history[index].Length )
			throw new InvalidDataException( "bad string table prefix" );

		return history[index].Substring( 0, length ) + reader.ReadString();
	}

	// returns the data attached to an entry
	private byte[] ReadData( BitReader reader )
	{
		if ( fixed_data_bits > 0 )
			return reader.ReadPacked( fixed_data_bits );

		return reader.ReadBytes( (int)reader.ReadBits( DATA_SIZE_BITS ) );
	}
}
