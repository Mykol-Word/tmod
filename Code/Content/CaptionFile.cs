using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

// what is shown for sounds while captions are on, by the names of those
public sealed class CaptionFile
{
	private const uint MAGIC = 0x44434356;
	private const int VERSION = 1;
	private const int HEADER = 24;
	private const int ENTRY = 12;

	private readonly byte[] contents;
	private readonly int block_size;
	private readonly int data;
	private readonly Dictionary<uint, int> entries = new();

	// reads the list in one of source's compiled files, throwing if it is not one
	public CaptionFile( byte[] contents )
	{
		this.contents = contents;

		if ( contents.Length < HEADER || ReadInt( 0 ) != MAGIC || ReadInt( 4 ) != VERSION )
			throw new InvalidDataException( "not a compiled list of captions" );

		block_size = (int)ReadInt( 12 );
		data = (int)ReadInt( 20 );
		var count = ReadInt( 16 );

		if ( count > (contents.Length - HEADER) / ENTRY || block_size <= 0 || data < 0 )
			throw new InvalidDataException( "the list of captions is cut off" );

		for ( var i = 0; i < count; i++ )
		{
			var place = HEADER + i * ENTRY;
			entries[ReadInt( place )] = place;
		}
	}

	// returns what is shown for the name of a sound, or null if nothing is
	public string Find( string name )
	{
		if ( !entries.TryGetValue( Crc32.Compute( Encoding.Latin1.GetBytes( name.ToLowerInvariant() ) ), out var place ) )
			return null;

		var start = data + (long)ReadInt( place + 4 ) * block_size + ReadShort( place + 8 );
		var length = ReadShort( place + 10 );
		return start < 0 || start + length > contents.Length ? null : Encoding.Unicode.GetString( contents, (int)start, length ).TrimEnd( '\0' );
	}

	private uint ReadInt( int place )
	{
		return BinaryPrimitives.ReadUInt32LittleEndian( contents.AsSpan( place ) );
	}

	private int ReadShort( int place )
	{
		return BinaryPrimitives.ReadUInt16LittleEndian( contents.AsSpan( place ) );
	}
}
