using System;
using System.Text;

public static class LuaTableLibrary
{
	public const int MAX_UNPACKED = 8000;

	public static void Add( LuaRuntime runtime )
	{
		runtime.AddLibrary( "table",
			("concat", Concat),
			("foreach", ForEach),
			("foreachi", ForEachItem),
			("getn", call => call.Return( call.Table( 1 ).Length )),
			("insert", Insert),
			("maxn", MaxNumber),
			("remove", Remove),
			("sort", Sort) );
	}

	private static int Concat( LuaCall call )
	{
		var table = call.Table( 1 );
		var separator = call.String( 2, "" );
		var first = call.Integer( 3, 1 );
		var last = call.Integer( 4, table.Length );
		var text = new StringBuilder();

		for ( var i = first; i <= last; i++ )
		{
			var value = table.Get( i );

			if ( !value.IsNumber && value.String is null )
				throw new LuaException( $"invalid value ({value.TypeName}) at index {i} in table for 'concat'" );

			text.Append( value.ToString() );

			if ( i < last )
				text.Append( separator );
		}

		return call.Return( text.ToString() );
	}

	private static int ForEach( LuaCall call )
	{
		var table = call.Table( 1 );
		var function = call.Callable( 2 );
		var key = LuaValue.Nil;

		while ( table.Next( ref key, out var value ) )
		{
			var result = call.Thread.Call( function, key, value );

			if ( !result.IsNil )
				return call.Return( result );
		}

		return call.Return();
	}

	private static int ForEachItem( LuaCall call )
	{
		var table = call.Table( 1 );
		var function = call.Callable( 2 );

		for ( var i = 1; i <= table.Length; i++ )
		{
			var result = call.Thread.Call( function, i, table.Get( i ) );

			if ( !result.IsNil )
				return call.Return( result );
		}

		return call.Return();
	}

	private static int Insert( LuaCall call )
	{
		var table = call.Table( 1 );
		var length = table.Length;

		if ( call.Count < 2 || call.Count > 3 )
			throw new LuaException( "wrong number of arguments to 'insert'" );

		var place = call.Count == 2 ? length + 1 : call.Integer( 2 );
		var value = call[call.Count];

		if ( place >= 1 && place <= length && !value.IsNil )
		{
			table.Insert( place, value );
			return call.Return( place );
		}

		for ( var i = length + 1; i > place; i-- )
		{
			table.Set( i, table.Get( i - 1 ) );
		}

		table.Set( place, value );
		return call.Return( place );
	}

	private static int MaxNumber( LuaCall call )
	{
		var table = call.Table( 1 );
		var key = LuaValue.Nil;
		var most = 0.0;

		while ( table.Next( ref key, out _ ) )
		{
			if ( key.IsNumber )
				most = Math.Max( most, key.Number );
		}

		return call.Return( most );
	}

	private static int Remove( LuaCall call )
	{
		var table = call.Table( 1 );
		var length = table.Length;
		var place = call.Integer( 2, length );

		if ( place >= 1 && place <= length )
			return call.Return( table.RemoveAt( place ) );

		if ( length == 0 )
			return call.Return( LuaValue.Nil );

		var removed = table.Get( place );
		table.Set( place, LuaValue.Nil );
		return call.Return( removed );
	}

	private static int Sort( LuaCall call )
	{
		var table = call.Table( 1 );
		var order = call[2].IsNil ? null : call.Callable( 2 );
		var values = table.GetList().ToArray();
		Sort( values, 0, values.Length - 1, call.Thread, order );
		table.SetList( 1, values );
		return call.Return();
	}

	// sorts the way lua does, so that values that compare as equal end up in the same order
	private static void Sort( LuaValue[] values, int low, int high, LuaThread thread, LuaFunction order )
	{
		bool IsLess( in LuaValue a, in LuaValue b )
		{
			thread.Runtime.Spend();
			return order is null ? thread.IsLess( a, b ) : thread.Call( order, a, b ).IsTrue;
		}

		while ( low < high )
		{
			if ( IsLess( values[high], values[low] ) )
				Swap( values, low, high );

			if ( high - low == 1 )
				return;

			var middle = (low + high) / 2;

			if ( IsLess( values[middle], values[low] ) )
				Swap( values, middle, low );
			else if ( IsLess( values[high], values[middle] ) )
				Swap( values, middle, high );

			if ( high - low == 2 )
				return;

			var pivot = values[middle];
			Swap( values, middle, high - 1 );
			var i = low;
			var j = high - 1;

			while ( true )
			{
				while ( IsLess( values[++i], pivot ) )
				{
					if ( i >= high )
						throw new LuaException( "invalid order function for sorting" );
				}

				while ( IsLess( pivot, values[--j] ) )
				{
					if ( j <= low )
						throw new LuaException( "invalid order function for sorting" );
				}

				if ( j < i )
					break;

				Swap( values, i, j );
			}

			Swap( values, high - 1, i );

			// the smaller half goes deeper, so the depth stays small
			if ( i - low < high - i )
			{
				Sort( values, low, i - 1, thread, order );
				low = i + 1;
			}
			else
			{
				Sort( values, i + 1, high, thread, order );
				high = i - 1;
			}
		}
	}

	private static void Swap( LuaValue[] values, int a, int b )
	{
		(values[a], values[b]) = (values[b], values[a]);
	}
}
