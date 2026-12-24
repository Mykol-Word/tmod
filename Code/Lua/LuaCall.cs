using System;

// what a native function was called with, counting from one, and where it leaves its results
public readonly struct LuaCall
{
	private readonly int first;

	public LuaThread Thread { get; }
	public LuaNative Function { get; }
	public int Count { get; }
	public LuaRuntime Runtime => Thread.Runtime;

	public LuaCall( LuaThread thread, LuaNative function, int first, int count )
	{
		Thread = thread;
		Function = function;
		this.first = first;
		Count = count;
	}

	// an argument, or nil past the last one
	public LuaValue this[int index] => index > Count ? default : Thread.Read( first + index - 1 );

	// returns an argument, throwing if it was left out
	public LuaValue Any( int index )
	{
		return index <= Count ? this[index] : throw Fail( index, "value expected" );
	}

	public double Number( int index )
	{
		return this[index].TryNumber( out var number ) ? number : throw Expected( index, "number" );
	}

	public double Number( int index, double fallback )
	{
		return this[index].IsNil ? fallback : Number( index );
	}

	// returns a number without its fraction, kept within what an int holds
	public int Integer( int index )
	{
		return (int)Math.Clamp( Number( index ), int.MinValue, int.MaxValue );
	}

	public int Integer( int index, int fallback )
	{
		return this[index].IsNil ? fallback : Integer( index );
	}

	// returns the text of a string or number
	public string String( int index )
	{
		var value = this[index];
		return value.String?.Text ?? (value.IsNumber ? LuaNumber.Format( value.Number ) : throw Expected( index, "string" ));
	}

	public string String( int index, string fallback )
	{
		return this[index].IsNil ? fallback : String( index );
	}

	public LuaTable Table( int index )
	{
		return this[index].Table ?? throw Expected( index, "table" );
	}

	public LuaFunction Callable( int index )
	{
		return this[index].Function ?? throw Expected( index, "function" );
	}

	// returns every argument from one on, which are only valid until lua is called
	public ReadOnlySpan<LuaValue> From( int index )
	{
		return index > Count ? default : Thread.Read( first + index - 1, Count - index + 1 );
	}

	public int Return()
	{
		return 0;
	}

	public int Return( in LuaValue value )
	{
		Thread.Write( first - 1, value );
		return 1;
	}

	public int Return( in LuaValue a, in LuaValue b )
	{
		Thread.Write( first - 1, a );
		Thread.Write( first, b );
		return 2;
	}

	public int Return( in LuaValue a, in LuaValue b, in LuaValue c )
	{
		Thread.Write( first - 1, a );
		Thread.Write( first, b );
		Thread.Write( first + 1, c );
		return 3;
	}

	public int Return( ReadOnlySpan<LuaValue> values )
	{
		Thread.Write( first - 1, values );
		return values.Length;
	}

	// returns the error for an argument of the wrong type
	public LuaException Expected( int index, string type )
	{
		return Fail( index, $"{type} expected, got {(index > Count ? "no value" : this[index].TypeName)}" );
	}

	// returns the error for an argument that cannot be used
	public LuaException Fail( int index, string problem )
	{
		var (kind, name) = Thread.FindCallName() ?? ("function", Function.Name);

		// a method's first argument is what it was called on
		if ( kind == "method" && --index == 0 )
			return new LuaException( $"calling '{name}' on bad self ({problem})" );

		return new LuaException( $"bad argument #{index} to '{name}' ({problem})" );
	}
}
