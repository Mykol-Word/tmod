using System;
using System.IO;

// a message of gmod's older kind that lua is reading
public sealed class LuaMessage : LuaUserdata
{
	public BitReader Reader { get; set; }

	// where the values start, after the message's name
	public int Start { get; init; }

	public override string Kind => "bf_read";
}

// gmod's older kind of messages from the server, which scripts still use
public static class UserMessageApi
{
	private const int ID = 26;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		api.AddClass( "bf_read", ID );

		void AddReader( string name, int bits, Func<BitReader, LuaValue> read, Func<LuaValue> fallback )
		{
			api.Add( $"bf_read:Read{name}", call =>
			{
				var reader = call.Object<LuaMessage>( 1, "bf_read" ).Reader;

				try
				{
					return call.Return( reader.Remaining < bits ? fallback() : read( reader ) );
				}
				catch ( InvalidDataException )
				{
					return call.Return( fallback() );
				}
			} );
		}

		AddReader( "Bool", 1, reader => reader.ReadBit(), () => LuaValue.False );
		AddReader( "Char", 8, reader => (sbyte)reader.ReadByte(), () => 0 );
		AddReader( "Short", 16, reader => (short)reader.ReadUShort(), () => 0 );
		AddReader( "Long", 32, reader => reader.ReadInt(), () => 0 );
		AddReader( "Float", 32, reader => reader.ReadFloat(), () => 0 );
		AddReader( "String", 0, reader => NetApi.ReadText( reader ), () => "" );
		AddReader( "Entity", 32, reader => lua.Entities.FindHandle( reader.ReadInt() ), () => lua.Entities.Null );
		AddReader( "Vector", 3, reader => VectorApi.Make( api, PropertyReader.ReadPosition( reader ) ), () => VectorApi.Make( api, default ) );
		AddReader( "VectorNormal", 3, reader => VectorApi.Make( api, NetApi.ReadNormal( reader ) ), () => VectorApi.Make( api, default ) );
		AddReader( "Angle", 3, reader => AngleApi.Make( api, PropertyReader.ReadPosition( reader ) ), () => AngleApi.Make( api, default ) );
		api.Add( "bf_read:Reset", call =>
		{
			var message = call.Object<LuaMessage>( 1, "bf_read" );
			message.Reader.Return( message.Start );
			return call.Return();
		} );
	}

	// passes a message from the server to the function lua hooked to its name
	public static void Receive( ClientLua lua, BitReader reader )
	{
		var name = NetApi.ReadText( reader );
		lua.CallLibrary( "usermessage", "IncomingMessage", name, new LuaMessage { Reader = reader, Start = reader.Position, Meta = lua.Api.GetClass( "bf_read" ) } );
	}
}
