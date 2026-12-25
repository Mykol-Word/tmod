using System;
using Vector = System.Numerics.Vector3;

// finds what is near a part of the world without going through everything in it
public sealed class BoxGrid<T>
{
	private const float CELL = 512;

	// a box over more cells than this is compared with everything instead
	private const float MOST_CELLS = 64;

	private sealed record Entry( T Item, Vector Low, Vector High )
	{
		public int Search { get; set; }
	}

	private readonly Dictionary<(int, int), List<Entry>> cells = new();
	private readonly List<Entry> all = new();
	private readonly List<Entry> wide = new();
	private int search;

	public void Clear()
	{
		cells.Clear();
		all.Clear();
		wide.Clear();
	}

	// adds something that fits in a box
	public void Add( T item, Vector low, Vector high )
	{
		var entry = new Entry( item, low, high );
		all.Add( entry );

		if ( IsWide( low, high ) )
		{
			wide.Add( entry );
			return;
		}

		foreach ( var cell in GetCells( low, high ) )
		{
			if ( !cells.TryGetValue( cell, out var entries ) )
				cells[cell] = entries = new();

			entries.Add( entry );
		}
	}

	// returns everything whose box touches another
	public List<T> Find( Vector low, Vector high )
	{
		var found = new List<T>();
		search++;

		if ( IsWide( low, high ) )
		{
			Collect( all, low, high, found );
			return found;
		}

		Collect( wide, low, high, found );

		foreach ( var cell in GetCells( low, high ) )
		{
			if ( cells.TryGetValue( cell, out var entries ) )
				Collect( entries, low, high, found );
		}

		return found;
	}

	// adds what touches a box and was not found in another cell already
	private void Collect( List<Entry> entries, Vector low, Vector high, List<T> found )
	{
		foreach ( var entry in entries )
		{
			if ( entry.Search == search || !Touches( entry, low, high ) )
				continue;

			entry.Search = search;
			found.Add( entry.Item );
		}
	}

	private static bool Touches( Entry entry, Vector low, Vector high )
	{
		return entry.Low.X <= high.X && entry.High.X >= low.X && entry.Low.Y <= high.Y && entry.High.Y >= low.Y && entry.Low.Z <= high.Z && entry.High.Z >= low.Z;
	}

	// returns true for boxes over many cells, and for those of scripts whose numbers are not real
	private static bool IsWide( Vector low, Vector high )
	{
		return !((GetCell( high.X ) - GetCell( low.X ) + 1) * (GetCell( high.Y ) - GetCell( low.Y ) + 1) <= MOST_CELLS);
	}

	private static float GetCell( float place )
	{
		return MathF.Floor( place / CELL );
	}

	private static IEnumerable<(int, int)> GetCells( Vector low, Vector high )
	{
		for ( var x = (int)GetCell( low.X ); x <= GetCell( high.X ); x++ )
		{
			for ( var y = (int)GetCell( low.Y ); y <= GetCell( high.Y ); y++ )
			{
				yield return (x, y);
			}
		}
	}
}
