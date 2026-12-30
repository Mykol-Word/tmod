using System;

public enum LuaType
{
	None = -1,
	Nil,
	Boolean,
	LightUserdata,
	Number,
	String,
	Table,
	Function,
	Userdata,
	Thread
}

// any lua value, where the reference tells the type and numbers are kept beside it
public struct LuaValue : IEquatable<LuaValue>
{
	// constants stay the same objects when the code is reloaded during play
	private const string NUMBER = "number";
	private const string TRUE = "true";
	private const string FALSE = "false";

	public static readonly LuaValue Nil = default;
	public static readonly LuaValue True = new( TRUE, 0 );
	public static readonly LuaValue False = new( FALSE, 0 );

	private object reference;
	private double number;

	public readonly bool IsNil => reference is null;
	public readonly bool IsNumber => ReferenceEquals( reference, NUMBER );
	public readonly bool IsTrue => reference is not null && !ReferenceEquals( reference, FALSE );
	public readonly double Number => number;
	public readonly LuaString String => reference as LuaString;
	public readonly LuaTable Table => reference as LuaTable;
	public readonly LuaFunction Function => reference as LuaFunction;

	// what the value refers to, which for numbers, booleans and nil means nothing outside this type
	public readonly object Reference => reference;

	public readonly LuaType Type => reference switch
	{
		null => LuaType.Nil,
		LuaString => LuaType.String,
		LuaTable => LuaType.Table,
		LuaFunction => LuaType.Function,
		LuaThread => LuaType.Thread,
		LuaUserdata => LuaType.Userdata,
		_ => IsNumber ? LuaType.Number : LuaType.Boolean
	};

	private LuaValue( object reference, double number )
	{
		this.reference = reference;
		this.number = number;
	}

	public LuaValue( double number ) : this( NUMBER, number )
	{
	}

	public LuaValue( LuaString value ) : this( value, 0 )
	{
	}

	public LuaValue( LuaTable value ) : this( value, 0 )
	{
	}

	public LuaValue( LuaFunction value ) : this( value, 0 )
	{
	}

	public LuaValue( LuaThread value ) : this( value, 0 )
	{
	}

	public LuaValue( LuaUserdata value ) : this( value, 0 )
	{
	}

	public static implicit operator LuaValue( double value ) => new( value );
	public static implicit operator LuaValue( bool value ) => value ? True : False;
	public static implicit operator LuaValue( string value ) => value is null ? Nil : new( LuaString.For( value ) );
	public static implicit operator LuaValue( LuaString value ) => new( value );
	public static implicit operator LuaValue( LuaTable value ) => new( value );
	public static implicit operator LuaValue( LuaFunction value ) => new( value );
	public static implicit operator LuaValue( LuaThread value ) => new( value );
	public static implicit operator LuaValue( LuaUserdata value ) => new( value );

	// returns a stack value for a captured variable, which lua code never sees
	public static LuaValue Hold( LuaCell cell )
	{
		return new LuaValue( cell, 0 );
	}

	// overwrites the value with a number, touching the reference only if it has to
	public void SetNumber( double value )
	{
		if ( !ReferenceEquals( reference, NUMBER ) )
			reference = NUMBER;

		number = value;
	}

	// returns true and the number if this is one, or a string that reads as one
	public readonly bool TryNumber( out double value )
	{
		value = number;
		return IsNumber || (reference is LuaString text && LuaNumber.TryParse( text.Text, out value ));
	}

	// returns the same value for a table to keep as a key, with its hash where only numbers have something else
	public readonly LuaValue ToKey()
	{
		return IsNumber ? this : new LuaValue( reference, GetHashCode() );
	}

	// returns true if a key a table keeps is the same as a value with the given hash, reading its text only if that is likely
	public readonly bool IsKeyFor( in LuaValue value, int hash )
	{
		if ( ReferenceEquals( reference, value.reference ) )
			return !IsNumber || number == value.number;

		return number == hash && value.reference is LuaString text && IsText( text );
	}

	// returns true if this is a text that reads the same as another
	public readonly bool IsText( LuaString text )
	{
		return reference is LuaString own && own.Text == text.Text;
	}

	// returns true if the values are the same without asking metatables
	public readonly bool Equals( LuaValue other )
	{
		if ( ReferenceEquals( reference, other.reference ) )
			return !IsNumber || number == other.number;

		return reference is LuaString text && other.reference is LuaString other_text && text.Equals( other_text );
	}

	public override readonly bool Equals( object other )
	{
		return other is LuaValue value && Equals( value );
	}

	public override readonly int GetHashCode()
	{
		if ( reference is LuaString text )
			return text.GetHashCode();

		// adding zero makes both zeros the same key
		return IsNumber ? (number + 0.0).GetHashCode() * 0x5bd1e995 >> 7 : reference?.GetHashCode() ?? 0;
	}

	// returns the text lua shows for a value without asking metatables
	public override readonly string ToString()
	{
		return reference switch
		{
			null => "nil",
			LuaString text => text.Text,
			LuaTable or LuaFunction or LuaThread or LuaUserdata => $"{TypeName}: 0x{reference.GetHashCode():x8}",
			_ => IsNumber ? LuaNumber.Format( number ) : IsTrue ? "true" : "false"
		};
	}

	// the name lua gives the type
	public readonly string TypeName => Type switch
	{
		LuaType.Nil => "nil",
		LuaType.Boolean => "boolean",
		LuaType.Number => "number",
		LuaType.String => "string",
		LuaType.Table => "table",
		LuaType.Function => "function",
		LuaType.Thread => "thread",
		_ => "userdata"
	};
}
