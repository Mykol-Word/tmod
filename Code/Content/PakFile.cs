using System;
using System.IO;
using System.IO.Compression;
using System.Text;

// the zip of files packed into a map, which may use lzma unlike most zips
public sealed class PakFile : IContentSource
{
	private const int END_MAGIC = 0x06054b50;
	private const int ENTRY_MAGIC = 0x02014b50;
	private const int END_SIZE = 22;
	private const int ENTRY_SIZE = 46;
	private const int LOCAL_SIZE = 30;
	private const int STORED = 0;
	private const int DEFLATED = 8;
	private const int LZMA = 14;
	private const int LZMA_PROPERTIES = 5;
	private const int LZMA_HEADER = 9;
	private const int MAX_FILE = 512 * 1024 * 1024;

	private readonly record struct Entry( int Method, int Offset, int Packed, int Size );

	private readonly ByteView data;
	private readonly Dictionary<string, Entry> entries = new();

	public IEnumerable<string> Files => entries.Keys;

	// reads the file list, throwing if it is malformed
	public PakFile( byte[] contents )
	{
		data = new ByteView( contents );
		var end = FindEnd();

		if ( end < 0 )
			return;

		var count = data.UShort( end + 10 );
		var at = data.Int( end + 16 );

		for ( var i = 0; i < count; i++ )
		{
			if ( data.Int( at ) != ENTRY_MAGIC )
				throw new InvalidDataException( "malformed file list" );

			var name = data.UShort( at + 28 );
			var path = Encoding.UTF8.GetString( data.Slice( at + ENTRY_SIZE, name ) ).Replace( '\\', '/' ).ToLowerInvariant();
			entries[path] = new Entry( data.UShort( at + 10 ), data.Int( at + 42 ), data.Int( at + 20 ), data.Int( at + 24 ) );
			at += ENTRY_SIZE + name + data.UShort( at + 30 ) + data.UShort( at + 32 );
		}
	}

	public bool Contains( string path )
	{
		return entries.ContainsKey( path );
	}

	public byte[] Read( string path )
	{
		var entry = entries[path];

		if ( entry.Size is < 0 or > MAX_FILE )
			throw new InvalidDataException( $"{path} is too large" );

		var start = entry.Offset + LOCAL_SIZE + data.UShort( entry.Offset + 26 ) + data.UShort( entry.Offset + 28 );
		var packed = data.Slice( start, entry.Packed );

		return entry.Method switch
		{
			STORED => packed.ToArray(),
			DEFLATED => Inflate( packed.ToArray(), entry.Size ),
			LZMA => Lzma.Decompress( [.. packed.Slice( LZMA_HEADER - LZMA_PROPERTIES, LZMA_PROPERTIES ), .. BitConverter.GetBytes( (ulong)entry.Size ), .. packed.Slice( LZMA_HEADER )] ),
			_ => throw new InvalidDataException( $"{path} is packed in an unknown way, {entry.Method}" )
		};
	}

	// returns where the closing record starts, or -1 if the zip is empty
	private int FindEnd()
	{
		for ( var i = data.Length - END_SIZE; i >= 0; i-- )
		{
			if ( data.Int( i ) == END_MAGIC )
				return i;
		}

		return -1;
	}

	private static byte[] Inflate( byte[] packed, int size )
	{
		using var stream = new DeflateStream( new MemoryStream( packed ), CompressionMode.Decompress );
		var result = new byte[size];
		stream.ReadExactly( result );
		return result;
	}
}
