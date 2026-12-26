using System;
using System.IO;
using System.Text;
using Vector = System.Numerics.Vector3;

// gmod's net library
public sealed class NetApi
{
	private const int MAX_BITS = 65533 * 8;
	private const int NAME_BITS = 16;
	private const int NORMAL_BITS = 11;
	private const int MATRIX_CELLS = 16;

	private readonly ClientLua lua;
	private BitReader reading;
	private BitWriter writing;
	private string writing_name;

	public NetApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;

		api.Add( "net.Start", Start );
		api.Add( "net.SendToServer", Send );
		api.Add( "net.Abort", call =>
		{
			writing = null;
			return call.Return();
		} );
		api.Add( "net.BytesWritten", call => writing is null ? call.Return() : call.Return( (writing.Position + NAME_BITS + 7) / 8 + 1, writing.Position + NAME_BITS + 8 ) );
		api.Add( "net.BytesLeft", call => reading is null ? call.Return() : call.Return( reading.Remaining / 8, reading.Remaining ) );

		AddReader( "Header", NAME_BITS, ( call, reader ) => reader.ReadUShort(), 0 );
		AddReader( "Bit", 1, ( call, reader ) => reader.ReadBits( 1 ), 0 );
		AddReader( "Float", 32, ( call, reader ) => reader.ReadFloat(), 0 );
		AddReader( "Double", 64, ( call, reader ) => BitConverter.UInt64BitsToDouble( reader.ReadULong() ), 0 );
		AddReader( "UInt64", 64, ( call, reader ) => reader.ReadULong().ToString(), "0" );
		AddReader( "Vector", 0, ( call, reader ) => VectorApi.Make( api, PropertyReader.ReadPosition( reader ) ), LuaValue.Nil );
		AddReader( "Angle", 0, ( call, reader ) => AngleApi.Make( api, PropertyReader.ReadPosition( reader ) ), LuaValue.Nil );
		AddReader( "Normal", 0, ( call, reader ) => VectorApi.Make( api, ReadNormal( reader ) ), LuaValue.Nil );
		AddReader( "Matrix", MATRIX_CELLS * 32, ( call, reader ) => new LuaMatrix { Cells = Enumerable.Range( 0, MATRIX_CELLS ).Select( _ => reader.ReadFloat() ).ToArray(), Meta = api.GetClass( "VMatrix" ) }, LuaValue.Nil );
		api.Add( "net.ReadUInt", call => ReadWhole( call, false ) );
		api.Add( "net.ReadInt", call => ReadWhole( call, true ) );
		api.Add( "net.ReadString", call => call.Return( reading is null ? "" : ReadText( reading ) ) );
		api.Add( "net.ReadData", call =>
		{
			// scripts often ask for more than there is, and get what is left
			var count = Math.Clamp( call.Integer( 1 ), 0, (reading?.Remaining ?? 0) / 8 );
			return call.Return( count > 0 ? Encoding.Latin1.GetString( reading.ReadBytes( count ) ) : "" );
		} );

		AddWriter( "Bit", ( call, writer ) => writer.WriteBit( call[1].IsNumber ? call[1].Number != 0 : call[1].IsTrue ) );
		AddWriter( "Bool", ( call, writer ) => writer.WriteBit( call[1].IsTrue ) );
		AddWriter( "Float", ( call, writer ) => writer.WriteFloat( (float)call.Number( 1 ) ) );
		AddWriter( "Double", ( call, writer ) => writer.WriteULong( BitConverter.DoubleToUInt64Bits( call.Number( 1 ) ) ) );
		AddWriter( "UInt64", ( call, writer ) => writer.WriteULong( ulong.TryParse( call.String( 1 ), out var number ) ? number : 0 ) );
		AddWriter( "UInt", ( call, writer ) => WriteWhole( call, writer ) );
		AddWriter( "Int", ( call, writer ) => WriteWhole( call, writer ) );
		AddWriter( "String", ( call, writer ) => WriteText( writer, call.String( 1 ) ) );
		AddWriter( "Vector", ( call, writer ) => WritePosition( writer, call.Vector( 1 ) ) );
		AddWriter( "Angle", ( call, writer ) => WritePosition( writer, call.Angle( 1 ) ) );
		AddWriter( "Normal", ( call, writer ) => WriteNormal( writer, call.Vector( 1 ) ) );
		AddWriter( "Matrix", ( call, writer ) =>
		{
			foreach ( var cell in call.Matrix( 1 ).Cells )
			{
				writer.WriteFloat( cell );
			}
		} );
		AddWriter( "Data", ( call, writer ) =>
		{
			var data = Encoding.Latin1.GetBytes( call.String( 1 ) );
			var count = Math.Clamp( call.Integer( 2, data.Length ), 0, MAX_BITS / 8 );
			Array.Resize( ref data, count );
			writer.WriteBytes( data );
		} );
	}

	// passes a message from the server to lua, starting with the number of its name
	public void Receive( BitReader message )
	{
		reading = message;
		lua.CallLibrary( "net", "Incoming", message.Remaining );
		reading = null;
	}

	private void AddReader( string name, int bits, Func<LuaCall, BitReader, LuaValue> read, LuaValue fallback )
	{
		lua.Api.Add( $"net.Read{name}", call =>
		{
			if ( reading is null || reading.Remaining < Math.Max( bits, 1 ) )
				return call.Return( fallback );

			try
			{
				return call.Return( read( call, reading ) );
			}
			catch ( InvalidDataException )
			{
				return call.Return( fallback );
			}
		} );
	}

	private void AddWriter( string name, Action<LuaCall, BitWriter> write )
	{
		lua.Api.Add( $"net.Write{name}", call =>
		{
			if ( writing is null )
				throw new LuaException( $"net.Write{name} called without net.Start" );

			if ( writing.Position <= MAX_BITS )
				write( call, writing );

			return call.Return();
		} );
	}

	private int Start( LuaCall call )
	{
		var name = call.String( 1 );

		if ( lua.Client.FindNetworkString( name ) == 0 )
			throw new LuaException( $"Calling net.Start with unpooled message name! [{name}]" );

		writing = new BitWriter();
		writing_name = name;
		return call.Return( LuaValue.True );
	}

	private int Send( LuaCall call )
	{
		if ( writing is null )
			throw new LuaException( "net.SendToServer called without net.Start" );

		var message = writing;
		writing = null;

		if ( message.Position > MAX_BITS )
			throw new LuaException( $"net message {writing_name} is too large" );

		if ( lua.Client.State == SignonState.Full )
			lua.Client.SendNetMessage( writing_name, message );

		return call.Return();
	}

	private static int CheckBits( LuaCall call, int index )
	{
		var bits = call.Integer( index );
		return bits is >= 1 and <= 32 ? bits : throw new LuaException( $"net.{call.Function.Name}: bitcount must be between 1 and 32, got {bits}" );
	}

	private int ReadWhole( LuaCall call, bool is_signed )
	{
		var bits = CheckBits( call, 1 );

		if ( reading is null || reading.Remaining < bits )
			return call.Return( 0 );

		return call.Return( is_signed ? reading.ReadSignedBits( bits ) : reading.ReadBits( bits ) );
	}

	private static void WriteWhole( LuaCall call, BitWriter writer )
	{
		writer.WriteBits( (uint)(long)call.Number( 1 ), CheckBits( call, 2 ) );
	}

	// returns the bytes up to the next zero or the end
	public static string ReadText( BitReader reader )
	{
		var text = new StringBuilder();

		while ( reader.Remaining >= 8 && reader.ReadByte() is not 0 and var next )
		{
			text.Append( (char)next );
		}

		return text.ToString();
	}

	private static void WriteText( BitWriter writer, string text )
	{
		var end = text.IndexOf( '\0' );
		writer.WriteBytes( Encoding.Latin1.GetBytes( end < 0 ? text : text[..end] ) );
		writer.WriteByte( 0 );
	}

	private static void WritePosition( BitWriter writer, Vector value )
	{
		const int INTEGER_BITS = 14;
		const int FRACTION_BITS = 5;
		var parts = new[] { value.X, value.Y, value.Z }.Select( axis => (IsNegative: axis < 0, Steps: (uint)(Math.Abs( axis ) * (1 << FRACTION_BITS))) ).ToArray();

		foreach ( var part in parts )
		{
			writer.WriteBit( part.Steps > 0 );
		}

		foreach ( var (is_negative, steps) in parts.Where( part => part.Steps > 0 ) )
		{
			var whole = steps >> FRACTION_BITS;
			var fraction = steps & (1 << FRACTION_BITS) - 1;
			writer.WriteBit( whole > 0 );
			writer.WriteBit( fraction > 0 );
			writer.WriteBit( is_negative );

			if ( whole > 0 )
				writer.WriteBits( whole - 1, INTEGER_BITS );

			if ( fraction > 0 )
				writer.WriteBits( fraction, FRACTION_BITS );
		}
	}

	// returns a direction whose third axis is only sent as a sign
	public static Vector ReadNormal( BitReader reader )
	{
		var has_x = reader.ReadBit();
		var has_y = reader.ReadBit();

		float ReadAxis()
		{
			var is_negative = reader.ReadBit();
			var size = reader.ReadBits( NORMAL_BITS ) / (float)((1 << NORMAL_BITS) - 1);
			return is_negative ? -size : size;
		}

		var x = has_x ? ReadAxis() : 0;
		var y = has_y ? ReadAxis() : 0;
		var z = MathF.Sqrt( Math.Max( 0, 1 - x * x - y * y ) );
		return new Vector( x, y, reader.ReadBit() ? -z : z );
	}

	private static void WriteNormal( BitWriter writer, Vector value )
	{
		const int LARGEST = (1 << NORMAL_BITS) - 1;
		var x = (uint)Math.Min( Math.Abs( value.X ) * LARGEST, LARGEST );
		var y = (uint)Math.Min( Math.Abs( value.Y ) * LARGEST, LARGEST );
		writer.WriteBit( x > 0 );
		writer.WriteBit( y > 0 );

		if ( x > 0 )
		{
			writer.WriteBit( value.X < 0 );
			writer.WriteBits( x, NORMAL_BITS );
		}

		if ( y > 0 )
		{
			writer.WriteBit( value.Y < 0 );
			writer.WriteBits( y, NORMAL_BITS );
		}

		writer.WriteBit( value.Z < 0 );
	}
}
