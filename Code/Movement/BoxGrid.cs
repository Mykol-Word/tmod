using System;
using Vector = System.Numerics.Vector3;

// finds what is near a part of the world without going through everything in it
public sealed class BoxGrid<T>
{
	private const float CELL = 512;

	// a box over more cells than this is compared with everything instead
	private const float MOST_CELLS = 64;

	// lines longer than this are not followed cell by cell
	private const float LONGEST_LINE = 131072;

	// what no longer counts is only cleared away once there is more of it than this besides half of everything
	private const int MOST_GONE = 64;

	private sealed record Entry( T Item, Vector Low, Vector High )
	{
		public int Search { get; set; }
		public bool IsGone { get; set; }
	}

	// an entry with its box beside it, as most are only looked at to find they are somewhere else
	private readonly record struct Spot( Vector Low, Vector High, Entry Entry );

	private readonly Dictionary<(int, int), List<Spot>> cells = new();
	private readonly List<Spot> all = new();
	private readonly List<Spot> wide = new();
	private readonly Dictionary<T, Entry> movers = new();
	private int gone;
	private int search;

	public void Clear()
	{
		cells.Clear();
		all.Clear();
		wide.Clear();
		movers.Clear();
		gone = 0;
	}

	// adds something that fits in a box and stays there
	public void Add( T item, Vector low, Vector high )
	{
		Put( new Entry( item, low, high ) );
	}

	// adds something that fits in a box, or moves it there if it was added like this before
	public void Move( T item, Vector low, Vector high )
	{
		if ( movers.TryGetValue( item, out var old ) && old.Low == low && old.High == high )
			return;

		Remove( item );
		Put( movers[item] = new Entry( item, low, high ) );
	}

	// takes away something that can move
	public void Remove( T item )
	{
		if ( !movers.Remove( item, out var entry ) )
			return;

		entry.IsGone = true;

		if ( ++gone > MOST_GONE + all.Count / 2 )
			Tidy();
	}

	// clears away what was moved or removed
	private void Tidy()
	{
		gone = 0;
		all.RemoveAll( spot => spot.Entry.IsGone );
		wide.RemoveAll( spot => spot.Entry.IsGone );

		foreach ( var entries in cells.Values )
		{
			entries.RemoveAll( spot => spot.Entry.IsGone );
		}
	}

	private void Put( Entry entry )
	{
		var (_, low, high) = entry;
		var spot = new Spot( low, high, entry );
		all.Add( spot );

		if ( IsWide( low, high ) )
		{
			wide.Add( spot );
			return;
		}

		foreach ( var cell in GetCells( low, high ) )
		{
			if ( !cells.TryGetValue( cell, out var entries ) )
				cells[cell] = entries = new();

			entries.Add( spot );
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

	// returns everything whose box is touched by another that moves in a straight line, given half its size
	public List<T> FindAlong( Vector start, Vector end, Vector half )
	{
		var (low, high) = (Vector.Min( start, end ) - half, Vector.Max( start, end ) + half);

		if ( !((high - low).Length() <= LONGEST_LINE) )
			return Find( low, high );

		var found = new List<T>();
		var way = end - start;
		search++;
		CollectAlong( wide, start, way, half, found );

		for ( var x = (int)GetCell( low.X ); x <= GetCell( high.X ); x++ )
		{
			// the part of the line that is over this row of cells
			var (from, to) = ClipLine( start.X, way.X, x * CELL - half.X, (x + 1) * CELL + half.X );
			var (left, right) = (start.Y + way.Y * from, start.Y + way.Y * to);

			for ( var y = (int)GetCell( MathF.Min( left, right ) - half.Y ); y <= GetCell( MathF.Max( left, right ) + half.Y ); y++ )
			{
				if ( cells.TryGetValue( (x, y), out var entries ) )
					CollectAlong( entries, start, way, half, found );
			}
		}

		return found;
	}

	// adds what a moving box touches and was not found in another cell already
	private void CollectAlong( List<Spot> entries, Vector start, Vector way, Vector half, List<T> found )
	{
		var (least, most) = (Vector.Min( start, start + way ) - half, Vector.Max( start, start + way ) + half);

		foreach ( var spot in entries )
		{
			// most are nowhere near, which is quicker to find out than where the line is
			if ( !Touches( spot, least, most ) || spot.Entry.IsGone || spot.Entry.Search == search )
				continue;

			spot.Entry.Search = search;
			var (low, high) = (spot.Low - half, spot.High + half);
			var (x, y, z) = (ClipLine( start.X, way.X, low.X, high.X ), ClipLine( start.Y, way.Y, low.Y, high.Y ), ClipLine( start.Z, way.Z, low.Z, high.Z ));

			if ( MathF.Max( x.From, MathF.Max( y.From, z.From ) ) <= MathF.Min( x.To, MathF.Min( y.To, z.To ) ) )
				found.Add( spot.Entry.Item );
		}
	}

	// returns which part of a line from 0 to 1 is between two places on an axis, which ends before it starts if there is none
	private static (float From, float To) ClipLine( float start, float way, float low, float high )
	{
		if ( way == 0 )
			return start >= low && start <= high ? (0, 1) : (1, 0);

		var (a, b) = ((low - start) / way, (high - start) / way);
		return (MathF.Max( MathF.Min( a, b ), 0 ), MathF.Min( MathF.Max( a, b ), 1 ));
	}

	// adds what touches a box and was not found in another cell already
	private void Collect( List<Spot> entries, Vector low, Vector high, List<T> found )
	{
		foreach ( var spot in entries )
		{
			if ( !Touches( spot, low, high ) || spot.Entry.IsGone || spot.Entry.Search == search )
				continue;

			spot.Entry.Search = search;
			found.Add( spot.Entry.Item );
		}
	}

	private static bool Touches( in Spot spot, Vector low, Vector high )
	{
		return spot.Low.X <= high.X && spot.High.X >= low.X && spot.Low.Y <= high.Y && spot.High.Y >= low.Y && spot.Low.Z <= high.Z && spot.High.Z >= low.Z;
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
