using System;
using System.Buffers.Binary;
using System.Text;

// a file lua has open
public sealed class LuaFile : LuaUserdata
{
	private byte[] contents;
	private int length;

	public string Path { get; init; }
	public bool IsWritable { get; init; }
	public bool IsOpen { get; set; } = true;
	public int Position { get; private set; }
	public int Length => length;

	public override string Kind => "File";

	public LuaFile( byte[] contents )
	{
		this.contents = contents;
		length = contents.Length;
	}

	public void Seek( long position )
	{
		Position = (int)Math.Clamp( position, 0, length );
	}

	// returns the bytes from here on and moves past them, however many there are up to the wanted number
	public ReadOnlySpan<byte> Read( int count )
	{
		var start = Position;
		Position += Math.Clamp( count, 0, length - start );
		return contents.AsSpan( start, Position - start );
	}

	public void Write( ReadOnlySpan<byte> bytes )
	{
		var end = Position + bytes.Length;

		if ( end > contents.Length )
			Array.Resize( ref contents, Math.Max( end, contents.Length * 2 ) );

		bytes.CopyTo( contents.AsSpan( Position ) );
		Position = end;
		length = Math.Max( length, end );
	}

	public byte[] ToArray()
	{
		return contents.AsSpan( 0, length ).ToArray();
	}
}

// gmod's file library, which can only write to a folder of its own
public static class FileApi
{
	private const int ID = 34;
	private const string DATA = "DATA";
	private const string LUA = "LUA";
	private const string DATA_FOLDER = "data/";
	private const int MAX_WRITTEN = 64 * 1024 * 1024;

	private static readonly string[] WRITABLE = [".txt", ".dat", ".json", ".xml", ".csv", ".dem", ".vcd", ".gma", ".mdl", ".phy", ".vvd", ".vtx", ".ani", ".vtf", ".vmt", ".png", ".jpg", ".jpeg", ".mp3", ".wav", ".ogg"];

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		api.AddClass( "File", ID );

		api.Add( "file.Exists", call => call.Return( Exists( lua, call.String( 1 ), GetRoot( call, 2 ) ) ) );
		api.Add( "file.IsDir", call => call.Return( IsFolder( lua, call.String( 1 ), GetRoot( call, 2 ) ) ) );
		api.Add( "file.Size", call => call.Return( GetSize( lua, call.String( 1 ), GetRoot( call, 2 ) ) ) );
		api.Add( "file.Time", call => call.Return( TryClean( call.String( 1 ), out var path ) && IsData( GetRoot( call, 2 ), ref path ) ? lua.Data.GetTime( path ) : 0 ) );
		api.Add( "file.Find", call => Find( lua, call ) );
		api.Add( "file.Open", call => Open( lua, call ) );
		api.Add( "file.Delete", call => Delete( lua, call ) );
		api.Add( "file.Rename", call => Rename( lua, call ) );
		api.Add( "file.CreateDir", call =>
		{
			if ( TryClean( call.String( 1 ), out var path ) )
				lua.Data.MakeFolder( path );

			return call.Return();
		} );
		api.Add( "file.AsyncRead", call => ReadLater( lua, call ) );

		api.Add( "File:__tostring", call => call.Return( Get( call ).IsOpen ? "File" : "File [NULL]" ) );
		api.Add( "File:Close", call => Close( lua, call ) );
		api.Add( "File:Flush", call => Save( lua, Get( call ) ) ? call.Return() : call.Return() );
		api.Add( "File:Size", call => Use( call, file => file.Length ) );
		api.Add( "File:Tell", call => Use( call, file => file.Position ) );
		api.Add( "File:EndOfFile", call => Use( call, file => file.Position >= file.Length ) );
		api.Add( "File:Seek", call => Use( call, file => file.Seek( (long)call.Number( 2 ) ) ) );
		api.Add( "File:Skip", call => Use( call, file => file.Seek( file.Position + (long)call.Number( 2 ) ) ) );
		api.Add( "File:Read", call => Use( call, file => ReadText( file, call.Integer( 2, file.Length - file.Position ) ) ) );
		api.Add( "File:ReadLine", call => Use( call, ReadLine ) );
		api.Add( "File:Write", call => Use( call, file => Write( file, Encoding.Latin1.GetBytes( call.String( 2 ) ) ) ) );

		AddNumber( "Byte", 1, bytes => bytes[0], ( bytes, value ) => bytes[0] = (byte)value );
		AddNumber( "Short", 2, bytes => BinaryPrimitives.ReadInt16LittleEndian( bytes ), ( bytes, value ) => BinaryPrimitives.WriteInt16LittleEndian( bytes, (short)value ) );
		AddNumber( "UShort", 2, bytes => BinaryPrimitives.ReadUInt16LittleEndian( bytes ), ( bytes, value ) => BinaryPrimitives.WriteInt16LittleEndian( bytes, (short)value ) );
		AddNumber( "Long", 4, bytes => BinaryPrimitives.ReadInt32LittleEndian( bytes ), ( bytes, value ) => BinaryPrimitives.WriteInt32LittleEndian( bytes, (int)value ) );
		AddNumber( "ULong", 4, bytes => BinaryPrimitives.ReadUInt32LittleEndian( bytes ), ( bytes, value ) => BinaryPrimitives.WriteInt32LittleEndian( bytes, (int)value ) );
		api.Add( "File:ReadBool", call => Use( call, file => file.Read( 1 ) is [var value] ? value != 0 : LuaValue.Nil ) );
		api.Add( "File:WriteBool", call => Use( call, file => Write( file, [call[2].IsTrue ? (byte)1 : (byte)0] ) ) );
		api.Add( "File:ReadFloat", call => Use( call, file => file.Read( 4 ) is { Length: 4 } bytes ? BinaryPrimitives.ReadSingleLittleEndian( bytes ) : LuaValue.Nil ) );
		api.Add( "File:WriteFloat", call => Use( call, file => Write( file, BitConverter.GetBytes( (float)call.Number( 2 ) ) ) ) );
		api.Add( "File:ReadDouble", call => Use( call, file => file.Read( 8 ) is { Length: 8 } bytes ? BinaryPrimitives.ReadDoubleLittleEndian( bytes ) : LuaValue.Nil ) );
		api.Add( "File:WriteDouble", call => Use( call, file => Write( file, BitConverter.GetBytes( call.Number( 2 ) ) ) ) );
		api.Add( "File:ReadUInt64", call => Use( call, file => file.Read( 8 ) is { Length: 8 } bytes ? BinaryPrimitives.ReadUInt64LittleEndian( bytes ).ToString() : LuaValue.Nil ) );
		api.Add( "File:WriteUInt64", call => Use( call, file => Write( file, BitConverter.GetBytes( ulong.TryParse( call.String( 2 ), out var number ) ? number : 0 ) ) ) );

		void AddNumber( string name, int size, ByteReader read, ByteWriter write )
		{
			api.Add( $"File:Read{name}", call => Use( call, file =>
			{
				var bytes = file.Read( size );
				return bytes.Length == size ? read( bytes ) : LuaValue.Nil;
			} ) );
			api.Add( $"File:Write{name}", call => Use( call, file =>
			{
				var bytes = new byte[size];
				write( bytes, (long)call.Number( 2 ) );
				Write( file, bytes );
			} ) );
		}
	}

	private delegate double ByteReader( ReadOnlySpan<byte> bytes );
	private delegate void ByteWriter( Span<byte> bytes, long value );

	private static LuaFile Get( LuaCall call )
	{
		return call.Object<LuaFile>( 1, "File" );
	}

	// gives what is read from an open file, or nothing if it was closed
	private static int Use( LuaCall call, Func<LuaFile, LuaValue> use )
	{
		var file = Get( call );
		return file.IsOpen ? call.Return( use( file ) ) : call.Return();
	}

	private static int Use( LuaCall call, Action<LuaFile> use )
	{
		var file = Get( call );

		if ( file.IsOpen )
			use( file );

		return call.Return();
	}

	private static void Write( LuaFile file, ReadOnlySpan<byte> bytes )
	{
		if ( file.IsWritable && (long)file.Position + bytes.Length <= MAX_WRITTEN )
			file.Write( bytes );
	}

	private static LuaValue ReadText( LuaFile file, int count )
	{
		var bytes = file.Read( count );
		return bytes.Length > 0 ? Encoding.Latin1.GetString( bytes ) : LuaValue.Nil;
	}

	private static LuaValue ReadLine( LuaFile file )
	{
		var start = file.Position;
		var rest = file.Read( file.Length - start );

		if ( rest.Length == 0 )
			return LuaValue.Nil;

		var end = rest.IndexOf( (byte)'\n' );
		var line = Encoding.Latin1.GetString( end < 0 ? rest : rest[..(end + 1)] );
		file.Seek( start + line.Length );
		return line;
	}

	private static string GetRoot( LuaCall call, int index )
	{
		return call[index].IsTrue && call[index].String is null ? "GAME" : call.String( index, DATA );
	}

	// returns false for a path that leads out of where it may
	private static bool TryClean( string path, out string clean )
	{
		clean = "";

		if ( path.Contains( '\0' ) || path.Contains( ':' ) )
			return false;

		var parts = path.Replace( '\\', '/' ).ToLowerInvariant().Split( '/', StringSplitOptions.RemoveEmptyEntries ).Where( part => part != "." ).ToList();
		clean = string.Join( '/', parts );
		return !parts.Contains( ".." );
	}

	// returns true if a path is one of lua's own files or something the player made, making it relative to their folder
	private static bool IsData( string root, ref string path )
	{
		if ( root.Equals( DATA, StringComparison.OrdinalIgnoreCase ) )
			return true;

		if ( path.StartsWith( CreationApi.DUPES ) || path.StartsWith( CreationApi.SAVES ) )
			return true;

		if ( !path.StartsWith( DATA_FOLDER ) )
			return false;

		path = path[DATA_FOLDER.Length..];
		return true;
	}

	private static bool IsLua( string root )
	{
		return root.StartsWith( LUA, StringComparison.OrdinalIgnoreCase ) || root.StartsWith( 'l' );
	}

	// returns a file from wherever its root says, or null if there is none
	public static byte[] Read( ClientLua lua, string name, string root )
	{
		if ( !TryClean( name, out var path ) )
			return null;

		if ( IsData( root, ref path ) )
			return lua.Data.Read( path );

		if ( IsLua( root ) )
			return lua.Scripts.Find( path ) is { } script ? lua.Scripts.Read( script ) : null;

		if ( path.StartsWith( "lua/" ) && lua.Scripts.Find( path["lua/".Length..] ) is { } file )
			return lua.Scripts.Read( file );

		return lua.Files.Read( path );
	}

	private static bool Exists( ClientLua lua, string name, string root )
	{
		if ( !TryClean( name, out var path ) )
			return false;

		if ( IsFolder( lua, name, root ) )
			return true;

		if ( IsData( root, ref path ) )
			return lua.Data.HasFile( path );

		if ( IsLua( root ) )
			return lua.Scripts.Find( path ) is not null;

		return lua.Files.Contains( path ) || path.StartsWith( "lua/" ) && lua.Scripts.Find( path["lua/".Length..] ) is not null;
	}

	private static bool IsFolder( ClientLua lua, string name, string root )
	{
		if ( !TryClean( name, out var path ) )
			return false;

		if ( IsData( root, ref path ) )
			return lua.Data.HasFolder( path );

		return IsLua( root ) ? lua.Scripts.GetFiles( path ).Count + lua.Scripts.GetFolders( path ).Count > 0 : lua.Files.GetNames( path ).Any();
	}

	private static double GetSize( ClientLua lua, string name, string root )
	{
		return Exists( lua, name, root ) && !IsFolder( lua, name, root ) ? Read( lua, name, root )?.Length ?? 0 : 0;
	}

	private static int Find( ClientLua lua, LuaCall call )
	{
		var root = GetRoot( call, 2 );
		var sorting = call.String( 3, "nameasc" );

		if ( !TryClean( call.String( 1 ), out var path ) )
			return call.Return( new LuaTable(), new LuaTable() );

		var is_data = IsData( root, ref path );
		var end = path.LastIndexOf( '/' );
		var folder = end < 0 ? "" : path[..end];
		var pattern = path[(end + 1)..];
		IEnumerable<string> files, folders;

		if ( is_data )
		{
			files = lua.Data.GetFiles( folder );
			folders = lua.Data.GetFolders( folder );
		}
		else if ( IsLua( root ) )
		{
			files = lua.Scripts.GetFiles( folder );
			folders = lua.Scripts.GetFolders( folder );
		}
		else
		{
			var names = lua.Files.GetNames( folder ).ToList();
			files = names.Where( name => !name.EndsWith( '/' ) );
			folders = names.Where( name => name.EndsWith( '/' ) ).Select( name => name[..^1] );
		}

		return call.Return( MakeList( files ), MakeList( folders ) );

		LuaTable MakeList( IEnumerable<string> names )
		{
			var matching = names.Where( name => Matches( name, pattern ) ).Distinct();
			var sorted = sorting switch
			{
				"namedesc" => matching.OrderByDescending( name => name.ToLowerInvariant(), StringComparer.Ordinal ),
				"dateasc" when is_data => matching.OrderBy( name => lua.Data.GetTime( $"{folder}/{name}".TrimStart( '/' ) ) ),
				"datedesc" when is_data => matching.OrderByDescending( name => lua.Data.GetTime( $"{folder}/{name}".TrimStart( '/' ) ) ),
				_ => matching.OrderBy( name => name.ToLowerInvariant(), StringComparer.Ordinal )
			};
			var list = new LuaTable();

			foreach ( var name in sorted )
			{
				list.Add( name );
			}

			return list;
		}
	}

	// returns true if a name fits a pattern where stars stand for anything
	private static bool Matches( string name, string pattern )
	{
		var parts = pattern.Split( '*' );

		if ( parts.Length == 1 )
			return name.Equals( pattern, StringComparison.OrdinalIgnoreCase );

		if ( name.Length < parts[0].Length + parts[^1].Length || !name.StartsWith( parts[0], StringComparison.OrdinalIgnoreCase ) || !name.EndsWith( parts[^1], StringComparison.OrdinalIgnoreCase ) )
			return false;

		var place = parts[0].Length;

		foreach ( var part in parts[1..^1] )
		{
			place = name.IndexOf( part, place, StringComparison.OrdinalIgnoreCase );

			if ( place < 0 )
				return false;

			place += part.Length;
		}

		return place <= name.Length - parts[^1].Length;
	}

	private static int Open( ClientLua lua, LuaCall call )
	{
		var name = call.String( 1 );
		var mode = call.String( 2 );
		var is_writing = mode.StartsWith( 'w' ) || mode.StartsWith( 'a' );
		byte[] contents;

		if ( is_writing )
		{
			if ( !TryClean( name, out var path ) || !IsData( GetRoot( call, 3 ), ref path ) || !CanWrite( lua, path ) )
				return call.Return( LuaValue.Nil );

			contents = mode.StartsWith( 'a' ) ? lua.Data.Read( path ) ?? [] : [];
			var file = new LuaFile( contents ) { Path = path, IsWritable = true, Meta = lua.Api.GetClass( "File" ) };
			file.Seek( contents.Length );
			lua.Data.Write( path, contents );
			return call.Return( file );
		}

		contents = Read( lua, name, GetRoot( call, 3 ) );
		return call.Return( contents is null ? LuaValue.Nil : new LuaFile( contents ) { Path = name, Meta = lua.Api.GetClass( "File" ) } );
	}

	// returns true for files that cannot do harm outside the game, in folders that exist
	private static bool CanWrite( ClientLua lua, string path )
	{
		var end = path.LastIndexOf( '/' );
		return WRITABLE.Any( path.EndsWith ) && path.IndexOfAny( ['<', '>', '|', '?', '*', '"'] ) < 0 && lua.Data.HasFolder( end < 0 ? "" : path[..end] );
	}

	private static bool Save( ClientLua lua, LuaFile file )
	{
		if ( !file.IsWritable || !file.IsOpen )
			return false;

		lua.Data.Write( file.Path, file.ToArray() );
		return true;
	}

	private static int Close( ClientLua lua, LuaCall call )
	{
		var file = Get( call );
		Save( lua, file );
		file.IsOpen = false;
		return call.Return();
	}

	private static int Delete( ClientLua lua, LuaCall call )
	{
		if ( !TryClean( call.String( 1 ), out var path ) || path.Length == 0 || !Exists( lua, path, DATA ) )
			return call.Return( LuaValue.False );

		if ( lua.Data.HasFolder( path ) && (lua.Data.GetFiles( path ).Any() || lua.Data.GetFolders( path ).Any()) )
			return call.Return( LuaValue.False );

		lua.Data.Delete( path );
		return call.Return( LuaValue.True );
	}

	private static int Rename( ClientLua lua, LuaCall call )
	{
		if ( !TryClean( call.String( 1 ), out var from ) || !TryClean( call.String( 2 ), out var to ) || !CanWrite( lua, to ) || lua.Data.Read( from ) is not { } contents )
			return call.Return( LuaValue.False );

		lua.Data.Write( to, contents );
		lua.Data.Delete( from );
		return call.Return( LuaValue.True );
	}

	// gives a file to a function on the next frame
	private static int ReadLater( ClientLua lua, LuaCall call )
	{
		var name = call.String( 1 );
		var root = GetRoot( call, 2 );
		var function = call.Callable( 3 );
		var contents = Read( lua, name, root );

		lua.RunLater( () => lua.Call( function, name, root, contents is null ? -1 : 0, contents is null ? LuaValue.Nil : Encoding.Latin1.GetString( contents ) ) );
		return call.Return( 0 );
	}
}
