using System;
using System.Globalization;
using System.Text;
using Vector = System.Numerics.Vector3;

// a 4 by 4 matrix by rows, whose columns are forward, left, up and the position
public sealed class LuaMatrix : LuaUserdata
{
	public const int SIZE = 4;

	public float[] Cells { get; set; } = MakeIdentity();

	public override string Kind => "VMatrix";

	public float this[int row, int column]
	{
		get => Cells[row * SIZE + column];
		set => Cells[row * SIZE + column] = value;
	}

	public Vector Translation
	{
		get => GetColumn( SIZE - 1 );
		set => SetColumn( SIZE - 1, value );
	}

	public Vector Scale => new( GetColumn( 0 ).Length(), GetColumn( 1 ).Length(), GetColumn( 2 ).Length() );

	public Vector Angles => SourceMath.GetAngles( SourceMath.Normalize( GetColumn( 0 ) ), SourceMath.Normalize( GetColumn( 1 ) ), SourceMath.Normalize( GetColumn( 2 ) ) );

	public static float[] MakeIdentity()
	{
		var cells = new float[SIZE * SIZE];

		for ( var i = 0; i < SIZE; i++ )
		{
			cells[i * SIZE + i] = 1;
		}

		return cells;
	}

	public Vector GetColumn( int column )
	{
		return new Vector( this[0, column], this[1, column], this[2, column] );
	}

	public void SetColumn( int column, Vector value )
	{
		this[0, column] = value.X;
		this[1, column] = value.Y;
		this[2, column] = value.Z;
	}

	// changes the directions and how far they reach, keeping the position
	public void SetAxes( Vector angles, Vector scale )
	{
		var (forward, left, up) = SourceMath.GetAxes( angles );
		SetColumn( 0, forward * scale.X );
		SetColumn( 1, left * scale.Y );
		SetColumn( 2, up * scale.Z );
	}

	// changes the directions and keeps the scale, which gmod applies after turning
	public void SetAngles( Vector angles )
	{
		var scale = Scale;
		var (forward, left, up) = SourceMath.GetAxes( angles );
		SetColumn( 0, forward * scale );
		SetColumn( 1, left * scale );
		SetColumn( 2, up * scale );
	}

	// returns the cells of this matrix with another applied inside it
	public float[] Multiply( LuaMatrix other )
	{
		var cells = new float[SIZE * SIZE];

		for ( var i = 0; i < cells.Length; i++ )
		{
			for ( var k = 0; k < SIZE; k++ )
			{
				cells[i] += this[i / SIZE, k] * other[k, i % SIZE];
			}
		}

		return cells;
	}

	// returns the cells that undo this matrix, or null if nothing does
	public float[] Invert()
	{
		var left = Array.ConvertAll( Cells, cell => (double)cell );
		var right = Array.ConvertAll( MakeIdentity(), cell => (double)cell );

		for ( var column = 0; column < SIZE; column++ )
		{
			var best = Enumerable.Range( column, SIZE - column ).MaxBy( row => Math.Abs( left[row * SIZE + column] ) );
			var pivot = left[best * SIZE + column];

			if ( Math.Abs( pivot ) < 1e-12 )
				return null;

			for ( var i = 0; i < SIZE; i++ )
			{
				(left[column * SIZE + i], left[best * SIZE + i]) = (left[best * SIZE + i], left[column * SIZE + i]);
				(right[column * SIZE + i], right[best * SIZE + i]) = (right[best * SIZE + i], right[column * SIZE + i]);
				left[column * SIZE + i] /= pivot;
				right[column * SIZE + i] /= pivot;
			}

			for ( var row = 0; row < SIZE; row++ )
			{
				var factor = row == column ? 0 : left[row * SIZE + column];

				for ( var i = 0; i < SIZE; i++ )
				{
					left[row * SIZE + i] -= factor * left[column * SIZE + i];
					right[row * SIZE + i] -= factor * right[column * SIZE + i];
				}
			}
		}

		return Array.ConvertAll( right, cell => (float)cell );
	}

	// returns the cells that undo this matrix if it only turns and moves
	public float[] InvertRigid()
	{
		var result = new LuaMatrix();

		for ( var i = 0; i < 3; i++ )
		{
			for ( var k = 0; k < 3; k++ )
			{
				result[i, k] = this[k, i];
			}

			result[i, 3] = -Vector.Dot( GetColumn( i ), Translation );
		}

		return result.Cells;
	}
}

// gmod's matrix class
public static class MatrixApi
{
	private const int ID = 29;
	private const int COUNT = LuaMatrix.SIZE * LuaMatrix.SIZE;
	private const float TOLERANCE = 0.001f;

	public static void Add( LuaApi api )
	{
		api.AddClass( "VMatrix", ID );

		LuaValue Make( float[] cells )
		{
			return new LuaMatrix { Cells = cells, Meta = api.GetClass( "VMatrix" ) };
		}

		LuaValue Combine( LuaCall call, Func<float, float, float> combine )
		{
			return Make( call.Matrix( 1 ).Cells.Zip( call.Matrix( 2 ).Cells, combine ).ToArray() );
		}

		int Set( LuaCall call, Func<LuaMatrix, float[]> change )
		{
			var matrix = call.Matrix( 1 );
			matrix.Cells = change( matrix ) ?? matrix.Cells;
			return call.Return();
		}

		int SetColumn( LuaCall call, int column, float sign )
		{
			call.Matrix( 1 ).SetColumn( column, call.Vector( 2 ) * sign );
			return call.Return();
		}

		int Invert( LuaCall call, Func<LuaMatrix, float[]> invert )
		{
			var matrix = call.Matrix( 1 );
			var inverse = invert( matrix );
			matrix.Cells = inverse ?? matrix.Cells;
			return call.Return( inverse is not null );
		}

		api.Add( "Global.Matrix", call => call.Return( Make( Read( call ) ) ) );
		api.Add( "VMatrix:__tostring", call => call.Return( Format( call.Matrix( 1 ) ) ) );
		api.Add( "VMatrix:__eq", call => call.Return( call.Matrix( 1 ).Cells.SequenceEqual( call.Matrix( 2 ).Cells ) ) );
		api.Add( "VMatrix:__add", call => call.Return( Combine( call, ( a, b ) => a + b ) ) );
		api.Add( "VMatrix:__sub", call => call.Return( Combine( call, ( a, b ) => a - b ) ) );
		api.Add( "VMatrix:__unm", call => call.Return( Make( call.Matrix( 1 ).Cells.Select( cell => -cell ).ToArray() ) ) );
		api.Add( "VMatrix:__mul", call => call.Return( call[2].Reference is LuaVector ? VectorApi.Make( api, Transform( call.Matrix( 1 ), call.Vector( 2 ) ) ) : Make( call.Matrix( 1 ).Multiply( call.Matrix( 2 ) ) ) ) );
		api.Add( "VMatrix:Add", call => Set( call, _ => ((LuaMatrix)Combine( call, ( a, b ) => a + b ).Reference).Cells ) );
		api.Add( "VMatrix:Sub", call => Set( call, _ => ((LuaMatrix)Combine( call, ( a, b ) => a - b ).Reference).Cells ) );
		api.Add( "VMatrix:Mul", call => Set( call, matrix => matrix.Multiply( call.Matrix( 2 ) ) ) );
		api.Add( "VMatrix:Set", call => Set( call, _ => call.Matrix( 2 ).Cells.ToArray() ) );
		api.Add( "VMatrix:Identity", call => Set( call, _ => LuaMatrix.MakeIdentity() ) );
		api.Add( "VMatrix:Zero", call => Set( call, _ => new float[COUNT] ) );
		api.Add( "VMatrix:SetUnpacked", call => Set( call, _ => Enumerable.Range( 2, COUNT ).Select( i => (float)call.Number( i ) ).ToArray() ) );
		api.Add( "VMatrix:Unpack", call => call.Return( call.Matrix( 1 ).Cells.Select( cell => (LuaValue)cell ).ToArray() ) );
		api.Add( "VMatrix:ToTable", call => call.Return( ToTable( call.Matrix( 1 ) ) ) );
		api.Add( "VMatrix:GetField", call => IsCell( call, out var row, out var column ) ? call.Return( call.Matrix( 1 )[row, column] ) : call.Return() );
		api.Add( "VMatrix:SetField", SetField );

		api.Add( "VMatrix:GetTranslation", call => call.Return( VectorApi.Make( api, call.Matrix( 1 ).Translation ) ) );
		api.Add( "VMatrix:GetAngles", call => call.Return( AngleApi.Make( api, call.Matrix( 1 ).Angles ) ) );
		api.Add( "VMatrix:GetScale", call => call.Return( VectorApi.Make( api, call.Matrix( 1 ).Scale ) ) );
		api.Add( "VMatrix:GetForward", call => call.Return( VectorApi.Make( api, call.Matrix( 1 ).GetColumn( 0 ) ) ) );
		api.Add( "VMatrix:GetRight", call => call.Return( VectorApi.Make( api, -call.Matrix( 1 ).GetColumn( 1 ) ) ) );
		api.Add( "VMatrix:GetUp", call => call.Return( VectorApi.Make( api, call.Matrix( 1 ).GetColumn( 2 ) ) ) );
		api.Add( "VMatrix:SetForward", call => SetColumn( call, 0, 1 ) );
		api.Add( "VMatrix:SetRight", call => SetColumn( call, 1, -1 ) );
		api.Add( "VMatrix:SetUp", call => SetColumn( call, 2, 1 ) );
		api.Add( "VMatrix:SetTranslation", call => SetColumn( call, 3, 1 ) );
		api.Add( "VMatrix:SetAngles", call =>
		{
			var matrix = call.Matrix( 1 );
			matrix.SetAngles( call.Angle( 2 ) );
			return call.Return();
		} );
		api.Add( "VMatrix:SetScale", call =>
		{
			var matrix = call.Matrix( 1 );
			var scale = call.Vector( 2 );
			matrix.SetColumn( 0, SourceMath.Normalize( matrix.GetColumn( 0 ) ) * scale.X );
			matrix.SetColumn( 1, SourceMath.Normalize( matrix.GetColumn( 1 ) ) * scale.Y );
			matrix.SetColumn( 2, SourceMath.Normalize( matrix.GetColumn( 2 ) ) * scale.Z );
			return call.Return();
		} );

		api.Add( "VMatrix:Translate", call => Set( call, matrix => matrix.Multiply( new LuaMatrix { Translation = call.Vector( 2 ) } ) ) );
		api.Add( "VMatrix:Rotate", call => Set( call, matrix => matrix.Multiply( MakeAxes( call.Angle( 2 ), Vector.One ) ) ) );
		api.Add( "VMatrix:Scale", call => Set( call, matrix => matrix.Multiply( MakeAxes( Vector.Zero, call.Vector( 2 ) ) ) ) );
		api.Add( "VMatrix:ScaleTranslation", call =>
		{
			call.Matrix( 1 ).Translation *= (float)call.Number( 2 );
			return call.Return();
		} );

		api.Add( "VMatrix:GetInverse", call => call.Return( call.Matrix( 1 ).Invert() is { } cells ? Make( cells ) : LuaValue.Nil ) );
		api.Add( "VMatrix:GetInverseTR", call => call.Return( Make( call.Matrix( 1 ).InvertRigid() ) ) );
		api.Add( "VMatrix:Invert", call => Invert( call, matrix => matrix.Invert() ) );
		api.Add( "VMatrix:InvertTR", call => Invert( call, matrix => matrix.InvertRigid() ) );
		api.Add( "VMatrix:GetTransposed", call => call.Return( Make( Transpose( call.Matrix( 1 ) ) ) ) );
		api.Add( "VMatrix:IsIdentity", call => call.Return( call.Matrix( 1 ).Cells.SequenceEqual( LuaMatrix.MakeIdentity() ) ) );
		api.Add( "VMatrix:IsZero", call => call.Return( call.Matrix( 1 ).Cells.All( cell => cell == 0 ) ) );
		api.Add( "VMatrix:IsRotationMatrix", call => call.Return( IsRotation( call.Matrix( 1 ) ) ) );
	}

	// returns the cells a constructor was given: a copy, a table of rows or nothing
	private static float[] Read( LuaCall call )
	{
		if ( call[1].Reference is LuaMatrix other )
			return other.Cells.ToArray();

		var cells = LuaMatrix.MakeIdentity();

		if ( call[1].Table is not { } rows )
			return cells;

		for ( var i = 0; i < COUNT; i++ )
		{
			if ( rows[i / LuaMatrix.SIZE + 1].Table is { } row && row[i % LuaMatrix.SIZE + 1].TryNumber( out var number ) )
				cells[i] = (float)number;
		}

		return cells;
	}

	private static LuaMatrix MakeAxes( Vector angles, Vector scale )
	{
		var matrix = new LuaMatrix();
		matrix.SetAxes( angles, scale );
		return matrix;
	}

	private static Vector Transform( LuaMatrix matrix, Vector point )
	{
		return matrix.GetColumn( 0 ) * point.X + matrix.GetColumn( 1 ) * point.Y + matrix.GetColumn( 2 ) * point.Z + matrix.Translation;
	}

	private static float[] Transpose( LuaMatrix matrix )
	{
		return Enumerable.Range( 0, COUNT ).Select( i => matrix[i % LuaMatrix.SIZE, i / LuaMatrix.SIZE] ).ToArray();
	}

	private static bool IsRotation( LuaMatrix matrix )
	{
		var (forward, left, up) = (matrix.GetColumn( 0 ), matrix.GetColumn( 1 ), matrix.GetColumn( 2 ));
		return (matrix.Scale - Vector.One).Length() < TOLERANCE && Math.Abs( Vector.Dot( forward, left ) ) < TOLERANCE && Math.Abs( Vector.Dot( forward, up ) ) < TOLERANCE && Math.Abs( Vector.Dot( left, up ) ) < TOLERANCE;
	}

	private static bool IsCell( LuaCall call, out int row, out int column )
	{
		row = call.Integer( 2 ) - 1;
		column = call.Integer( 3 ) - 1;
		return row is >= 0 and < LuaMatrix.SIZE && column is >= 0 and < LuaMatrix.SIZE;
	}

	private static int SetField( LuaCall call )
	{
		if ( IsCell( call, out var row, out var column ) )
			call.Matrix( 1 )[row, column] = (float)call.Number( 4 );

		return call.Return();
	}

	private static LuaTable ToTable( LuaMatrix matrix )
	{
		var table = new LuaTable();

		foreach ( var cells in matrix.Cells.Chunk( LuaMatrix.SIZE ) )
		{
			var row = new LuaTable();

			foreach ( var cell in cells )
			{
				row.Add( cell );
			}

			table.Add( row );
		}

		return table;
	}

	private static string Format( LuaMatrix matrix )
	{
		var text = new StringBuilder();

		foreach ( var row in matrix.Cells.Chunk( LuaMatrix.SIZE ) )
		{
			text.Append( text.Length > 0 ? "\n[" : "[" ).Append( string.Join( ",\t", row.Select( cell => cell.ToString( "0.00000", CultureInfo.InvariantCulture ) ) ) ).Append( ']' );
		}

		return text.ToString();
	}
}
