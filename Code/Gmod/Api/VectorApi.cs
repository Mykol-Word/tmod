using System;
using System.Globalization;
using Vector = System.Numerics.Vector3;

// a point or direction, or angles as pitch, yaw and roll, which lua can change in place
public sealed class LuaVector : LuaUserdata
{
	public Vector Value;

	// true if this holds angles
	public bool IsAngle { get; init; }

	public override string Kind => IsAngle ? "Angle" : "Vector";

	public override bool TryGet( in LuaValue key, out LuaValue value )
	{
		var axis = FindAxis( key );
		value = axis < 0 ? default : Value[axis];
		return axis >= 0;
	}

	public override bool TrySet( in LuaValue key, in LuaValue value )
	{
		var axis = FindAxis( key );

		if ( axis < 0 || !value.TryNumber( out var number ) )
			return false;

		Value[axis] = (float)number;
		return true;
	}

	// returns which of the three numbers a key means, or -1
	private int FindAxis( in LuaValue key )
	{
		if ( key.IsNumber )
			return key.Number is 1 or 2 or 3 ? (int)key.Number - 1 : -1;

		return key.String?.Text switch
		{
			"x" or "X" => 0,
			"y" or "Y" => 1,
			"z" or "Z" => 2,
			"p" or "P" or "pitch" when IsAngle => 0,
			"yaw" when IsAngle => 1,
			"r" or "R" or "roll" when IsAngle => 2,
			"r" when !IsAngle => 0,
			"g" when !IsAngle => 1,
			"b" when !IsAngle => 2,
			_ => -1
		};
	}
}

// gmod's vector class
public static class VectorApi
{
	private const int ID = 10;
	private const int COMPONENTS = 3;

	public static void Add( LuaApi api )
	{
		api.AddClass( "Vector", ID );
		AddShared( api, "Vector" );
		var random = new Random();

		api.Add( "Global.Vector", call => call.Return( Make( api, Read( call, "Vector" ) ) ) );
		api.Add( "Global.LerpVector", call => call.Return( Make( api, call.Vector( 2 ) + (call.Vector( 3 ) - call.Vector( 2 )) * (float)call.Number( 1 ) ) ) );
		api.Add( "Global.OrderVectors", Order );
		api.Add( "Vector:__tostring", call => call.Return( Format( call.Vector( 1 ), "0.000000" ) ) );
		api.Add( "Vector:__mul", call => call.Return( Make( api, Multiply( call ) ) ) );
		api.Add( "Vector:__div", call => call.Return( Make( api, call[2].Reference is LuaVector other ? call.Vector( 1 ) / other.Value : call.Vector( 1 ) / (float)call.Number( 2 ) ) ) );

		api.Add( "Vector:Length", call => call.Return( call.Vector( 1 ).Length() ) );
		api.Add( "Vector:LengthSqr", call => call.Return( call.Vector( 1 ).LengthSquared() ) );
		api.Add( "Vector:Length2D", call => call.Return( Flatten( call.Vector( 1 ) ).Length() ) );
		api.Add( "Vector:Length2DSqr", call => call.Return( Flatten( call.Vector( 1 ) ).LengthSquared() ) );
		api.Add( "Vector:Distance", call => call.Return( Vector.Distance( call.Vector( 1 ), call.Vector( 2 ) ) ) );
		api.Add( "Vector:DistToSqr", call => call.Return( Vector.DistanceSquared( call.Vector( 1 ), call.Vector( 2 ) ) ) );
		api.Add( "Vector:Distance2D", call => call.Return( Flatten( call.Vector( 1 ) - call.Vector( 2 ) ).Length() ) );
		api.Add( "Vector:Distance2DSqr", call => call.Return( Flatten( call.Vector( 1 ) - call.Vector( 2 ) ).LengthSquared() ) );
		api.Add( "Vector:Dot", call => call.Return( Vector.Dot( call.Vector( 1 ), call.Vector( 2 ) ) ) );
		api.Add( "Vector:DotProduct", call => call.Return( Vector.Dot( call.Vector( 1 ), call.Vector( 2 ) ) ) );
		api.Add( "Vector:Cross", call => call.Return( Make( api, Vector.Cross( call.Vector( 1 ), call.Vector( 2 ) ) ) ) );
		api.Add( "Vector:GetNormalized", call => call.Return( Make( api, SourceMath.Normalize( call.Vector( 1 ) ) ) ) );
		api.Add( "Vector:GetNormal", call => call.Return( Make( api, SourceMath.Normalize( call.Vector( 1 ) ) ) ) );
		api.Add( "Vector:GetNegated", call => call.Return( Make( api, -call.Vector( 1 ) ) ) );
		api.Add( "Vector:Negate", call => Change( call, value => -value ) );
		api.Add( "Vector:Normalize", call => Change( call, SourceMath.Normalize ) );
		api.Add( "Vector:Rotate", call => Change( call, value => SourceMath.Rotate( value, call.Angle( 2 ) ) ) );
		api.Add( "Vector:Angle", call => call.Return( AngleApi.Make( api, SourceMath.GetAngles( call.Vector( 1 ) ) ) ) );
		api.Add( "Vector:AngleEx", call => call.Return( AngleApi.Make( api, SourceMath.GetAngles( call.Vector( 1 ), call.Vector( 2 ) ) ) ) );
		api.Add( "Vector:Random", call => Change( call, _ => MakeRandom( call, random, -1, 1 ) ) );
		api.Add( "Vector:WithinAABox", IsInBox );
	}

	// adds what vectors and angles have in common
	public static void AddShared( LuaApi api, string type )
	{
		var is_angle = type == "Angle";

		Vector Get( LuaCall call, int index )
		{
			return is_angle ? call.Angle( index ) : call.Vector( index );
		}

		LuaValue Wrap( Vector value )
		{
			return is_angle ? AngleApi.Make( api, value ) : Make( api, value );
		}

		api.Add( $"{type}:__add", call => call.Return( Wrap( Get( call, 1 ) + Get( call, 2 ) ) ) );
		api.Add( $"{type}:__sub", call => call.Return( Wrap( Get( call, 1 ) - Get( call, 2 ) ) ) );
		api.Add( $"{type}:__unm", call => call.Return( Wrap( -Get( call, 1 ) ) ) );
		api.Add( $"{type}:__eq", call => call.Return( Get( call, 1 ) == Get( call, 2 ) ) );
		api.Add( $"{type}:__newindex", SetKey );
		api.Add( $"{type}:Add", call => Change( call, value => value + Get( call, 2 ) ) );
		api.Add( $"{type}:Sub", call => Change( call, value => value - Get( call, 2 ) ) );
		api.Add( $"{type}:Div", call => Change( call, value => value / (float)call.Number( 2 ) ) );
		api.Add( $"{type}:Mul", call => Change( call, value => call[2].Reference is LuaVector other ? value * other.Value : value * (float)call.Number( 2 ) ) );
		api.Add( $"{type}:Set", call => Change( call, _ => Get( call, 2 ) ) );
		api.Add( $"{type}:SetUnpacked", call => Change( call, _ => new Vector( (float)call.Number( 2 ), (float)call.Number( 3 ), (float)call.Number( 4 ) ) ) );
		api.Add( $"{type}:Zero", call => Change( call, _ => Vector.Zero ) );
		api.Add( $"{type}:IsZero", call => call.Return( Get( call, 1 ) == Vector.Zero ) );
		api.Add( $"{type}:IsEqualTol", call => call.Return( IsNear( Get( call, 1 ) - Get( call, 2 ), (float)call.Number( 3 ) ) ) );
		api.Add( $"{type}:Unpack", call => call.Return( Get( call, 1 ).X, Get( call, 1 ).Y, Get( call, 1 ).Z ) );
		api.Add( $"{type}:ToTable", call =>
		{
			var value = Get( call, 1 );
			return call.Return( new LuaTable { [1] = value.X, [2] = value.Y, [3] = value.Z } );
		} );
	}

	// returns a new vector lua can use
	public static LuaValue Make( LuaApi api, Vector value )
	{
		return new LuaVector { Value = value, Meta = api.GetClass( "Vector" ) };
	}

	// returns the three numbers a constructor was given as numbers, a copy or text, which are 0 where they make no sense
	public static Vector Read( LuaCall call, string type )
	{
		if ( call[1].Reference is LuaVector other )
			return other.Kind == type ? other.Value : Vector.Zero;

		if ( call[1].String is { } text )
			return Parse( text.Text );

		var value = Vector.Zero;

		for ( var i = 0; i < COMPONENTS; i++ )
		{
			value[i] = call[i + 1].TryNumber( out var number ) ? (float)number : 0;
		}

		return value;
	}

	// returns three numbers written with spaces between them, or zeros if they are not
	public static Vector Parse( string text )
	{
		var parts = text.Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		var value = Vector.Zero;

		if ( parts.Length < COMPONENTS )
			return value;

		for ( var i = 0; i < COMPONENTS; i++ )
		{
			if ( !float.TryParse( parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) )
				return Vector.Zero;

			value[i] = number;
		}

		return value;
	}

	// returns the three numbers with spaces between them
	public static string Format( Vector value, string format )
	{
		string Write( double number )
		{
			return number.ToString( format, CultureInfo.InvariantCulture );
		}

		return $"{Write( value.X )} {Write( value.Y )} {Write( value.Z )}";
	}

	// changes the vector or angle a method was called on
	public static int Change( LuaCall call, Func<Vector, Vector> change )
	{
		if ( call[1].Reference is not LuaVector target )
			throw call.Expected( 1, "Vector" );

		target.Value = change( target.Value );
		return call.Return();
	}

	// returns three random numbers within the range given as arguments
	public static Vector MakeRandom( LuaCall call, Random random, float low, float high )
	{
		var from = (float)call.Number( 2, low );
		var to = (float)call.Number( 3, high );
		return new Vector( from ) + new Vector( random.NextSingle(), random.NextSingle(), random.NextSingle() ) * (to - from);
	}

	private static Vector Multiply( LuaCall call )
	{
		if ( call[1].IsNumber )
			return call.Vector( 2 ) * (float)call.Number( 1 );

		return call[2].Reference is LuaVector { IsAngle: false } other ? call.Vector( 1 ) * other.Value : call.Vector( 1 ) * (float)call.Number( 2 );
	}

	private static Vector Flatten( Vector value )
	{
		return value with { Z = 0 };
	}

	private static bool IsNear( Vector difference, float tolerance )
	{
		var size = Vector.Abs( difference );
		return size.X <= tolerance && size.Y <= tolerance && size.Z <= tolerance;
	}

	// refuses values that are not numbers, and ignores keys that do not exist as gmod does
	private static int SetKey( LuaCall call )
	{
		call.Number( 3 );
		return call.Return();
	}

	private static int Order( LuaCall call )
	{
		var first = (LuaVector)call[1].Reference;
		var second = (LuaVector)call[2].Reference;
		(first.Value, second.Value) = (Vector.Min( call.Vector( 1 ), call.Vector( 2 ) ), Vector.Max( call.Vector( 1 ), call.Vector( 2 ) ));
		return call.Return();
	}

	private static int IsInBox( LuaCall call )
	{
		var point = call.Vector( 1 );
		var low = Vector.Min( call.Vector( 2 ), call.Vector( 3 ) );
		var high = Vector.Max( call.Vector( 2 ), call.Vector( 3 ) );
		return call.Return( Vector.Clamp( point, low, high ) == point );
	}
}
