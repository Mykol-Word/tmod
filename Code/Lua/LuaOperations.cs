using System;

// what lua's operators do, including for values whose metatables decide
public sealed partial class LuaThread
{
	private const int MAX_CHAIN = 100;
	private const int MAX_TEXT = 128 * 1024 * 1024;

	// says that an instruction's value has no name in the source worth telling
	private const int UNNAMED = -1;

	// returns a value's field the way lua code would see it
	public LuaValue Index( in LuaValue target, in LuaValue key )
	{
		return Index( target, key, UNNAMED );
	}

	private LuaValue Index( LuaValue target, in LuaValue key, int operand )
	{
		var found = Find( ref target, key, operand, out var handler );
		return handler is null ? found : Call( handler, target, key );
	}

	// returns a value's field, or gives the function that knows it and what to ask that about
	private LuaValue Find( ref LuaValue target, in LuaValue key, int operand, out LuaFunction function )
	{
		function = null;

		for ( var i = 0; i < MAX_CHAIN; i++ )
		{
			LuaValue handler;

			if ( target.Table is { } table )
			{
				var value = table.Get( key );

				if ( !value.IsNil || table.Meta is null )
					return value;

				handler = table.Meta.GetIndexHandler();

				if ( handler.IsNil )
					return default;
			}
			else
			{
				if ( target.Reference is LuaUserdata userdata && userdata.TryGet( key, out var known ) )
					return known;

				handler = Runtime.GetMeta( target )?.GetIndexHandler() ?? default;

				if ( handler.IsNil )
					throw Complain( "index", target, i == 0 ? operand : UNNAMED );
			}

			if ( handler.Reference is LuaNative { Getter: { } getter } )
				return getter( this, target, key );

			if ( (function = handler.Function) is not null )
				return default;

			target = handler;
		}

		throw new LuaException( "'__index' chain too long; possible loop" );
	}

	// changes a value's field the way lua code would
	public void SetIndex( in LuaValue target, in LuaValue key, in LuaValue value )
	{
		SetIndex( target, key, value, UNNAMED );
	}

	private void SetIndex( LuaValue target, LuaValue key, LuaValue value, int operand )
	{
		for ( var i = 0; i < MAX_CHAIN; i++ )
		{
			LuaValue handler;

			if ( target.Table is { } table )
			{
				handler = table.Meta is null || !table.Get( key ).IsNil ? default : table.Meta.GetEvent( LuaEvent.NewIndex );

				if ( handler.IsNil )
				{
					table.Set( key, value );
					return;
				}
			}
			else
			{
				if ( target.Reference is LuaUserdata userdata && userdata.TrySet( key, value ) )
					return;

				handler = Runtime.GetEvent( target, LuaEvent.NewIndex );

				if ( handler.IsNil )
					throw Complain( "index", target, i == 0 ? operand : UNNAMED );
			}

			if ( handler.Function is not null )
			{
				Call( handler, target, key, value );
				return;
			}

			target = handler;
		}

		throw new LuaException( "'__newindex' chain too long; possible loop" );
	}

	private LuaValue Calculate( LuaOp op, LuaValue a, LuaValue b )
	{
		if ( a.TryNumber( out var left ) && b.TryNumber( out var right ) )
			return LuaArithmetic.Calculate( op, left, right );

		var name = LuaArithmetic.GetEvent( op );
		var handler = Runtime.GetEvent( a, name );

		if ( handler.IsNil )
			handler = Runtime.GetEvent( b, name );

		if ( !handler.IsNil )
			return Call( handler, a, b );

		var is_first = !a.TryNumber( out _ );
		throw Complain( "perform arithmetic on", is_first ? a : b, is_first ? 0 : 1 );
	}

	// returns true if the values are equal, which their metatables decide if both handle it the same way
	public bool AreEqual( in LuaValue a, in LuaValue b )
	{
		if ( a.Equals( b ) )
			return true;

		var can_decide = (a.Table is not null && b.Table is not null) || (a.Reference is LuaUserdata && b.Reference is LuaUserdata);

		if ( !can_decide )
			return false;

		var handler = Runtime.GetEvent( a, LuaEvent.Eq );
		return !handler.IsNil && handler.Equals( Runtime.GetEvent( b, LuaEvent.Eq ) ) && Call( handler, a, b ).IsTrue;
	}

	public bool IsLess( in LuaValue a, in LuaValue b )
	{
		if ( a.IsNumber && b.IsNumber )
			return a.Number < b.Number;

		if ( a.String is { } left && b.String is { } right )
			return string.CompareOrdinal( left.Text, right.Text ) < 0;

		return TryCompare( LuaEvent.Lt, a, b ) ?? throw CannotCompare( a, b );
	}

	public bool IsLessEqual( in LuaValue a, in LuaValue b )
	{
		if ( a.IsNumber && b.IsNumber )
			return a.Number <= b.Number;

		if ( a.String is { } left && b.String is { } right )
			return string.CompareOrdinal( left.Text, right.Text ) <= 0;

		return TryCompare( LuaEvent.Le, a, b ) ?? !TryCompare( LuaEvent.Lt, b, a ) ?? throw CannotCompare( a, b );
	}

	// returns what the metatables say of a comparison, or null unless both handle it the same way
	private bool? TryCompare( LuaEvent name, in LuaValue a, in LuaValue b )
	{
		var handler = Runtime.GetEvent( a, name );
		return handler.IsNil || !handler.Equals( Runtime.GetEvent( b, name ) ) ? null : Call( handler, a, b ).IsTrue;
	}

	private LuaValue GetLength( in LuaValue value )
	{
		if ( value.String is { } text )
			return text.Text.Length;

		if ( value.Table is { } table )
			return table.Length;

		var handler = Runtime.GetEvent( value, LuaEvent.Len );
		return handler.IsNil ? throw Complain( "get length of", value, 0 ) : Call( handler, value );
	}

	// joins the values in a run of places from the last to the first
	private LuaValue Join( int first, int count )
	{
		var last = first + count - 1;
		var result = stack[last];

		while ( last > first )
		{
			var start = last;

			// everything that is text joins in one go
			while ( start > first && IsText( result ) && IsText( stack[start - 1] ) )
			{
				start--;
			}

			if ( start < last )
			{
				result = JoinTexts( start, last - start, result );
				last = start;
				continue;
			}

			var left = stack[last - 1];
			var handler = Runtime.GetEvent( left, LuaEvent.Concat );

			if ( handler.IsNil )
				handler = Runtime.GetEvent( result, LuaEvent.Concat );

			if ( handler.IsNil )
				throw IsText( left ) ? Complain( "concatenate", result, last == first + count - 1 ? last - first : UNNAMED ) : Complain( "concatenate", left, last - 1 - first );

			result = Call( handler, left, result );
			last--;
		}

		return result;
	}

	private LuaValue JoinTexts( int first, int count, in LuaValue last )
	{
		var end = last.ToString();

		if ( count == 1 )
			return Limit( string.Concat( stack[first].ToString(), end ) );

		var parts = new string[count + 1];
		var length = (long)end.Length;

		for ( var i = 0; i < count; i++ )
		{
			parts[i] = stack[first + i].ToString();
			length += parts[i].Length;
		}

		if ( length > MAX_TEXT )
			throw new LuaException( "string length overflow" );

		parts[count] = end;
		return string.Concat( parts );
	}

	private static string Limit( string text )
	{
		return text.Length > MAX_TEXT ? throw new LuaException( "string length overflow" ) : text;
	}

	private static bool IsText( in LuaValue value )
	{
		return value.IsNumber || value.Reference is LuaString;
	}

	// returns the error for a value that cannot do something, with what the source calls it if that is known
	private LuaException Complain( string action, in LuaValue value, int operand )
	{
		var name = "";

		if ( operand != UNNAMED && frame_count > 0 && frames[frame_count - 1].FindName( operand ) is { } known )
			name = $"{known.Kind} '{known.Name}' ";

		return new LuaException( name == "" ? $"attempt to {action} a {value.TypeName} value" : $"attempt to {action} {name}(a {value.TypeName} value)" );
	}

	private static LuaException CannotCompare( in LuaValue a, in LuaValue b )
	{
		return new LuaException( a.TypeName == b.TypeName ? $"attempt to compare two {a.TypeName} values" : $"attempt to compare {a.TypeName} with {b.TypeName}" );
	}
}
