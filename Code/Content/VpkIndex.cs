using System;
using System.IO;
using System.Text;

// where a file is in one of the archives of a package, whose first bytes may be kept in the index
public readonly record struct VpkEntry( ushort Archive, uint Offset, int Length, byte[] Start );

// the list of files in one of source's packages, which is its _dir.vpk
public sealed class VpkIndex
{
	// the archive number of what is kept behind the list itself
	public const ushort OWN = 0x7fff;

	private const uint MAGIC = 0x55aa1234;
	private const ushort END = 0xffff;
	private const int SECOND_HEADER = 16;

	// stands for an empty name
	private const string NOTHING = " ";

	private readonly Dictionary<string, VpkEntry> entries = new( StringComparer.OrdinalIgnoreCase );

	// where the list ends and the files kept behind it start
	public long End { get; }

	// reads the list, throwing if it is malformed
	public VpkIndex( byte[] data )
	{
		var reader = new BinaryReader( new MemoryStream( data ) );

		if ( reader.ReadUInt32() != MAGIC )
			throw new InvalidDataException( "not a vpk" );

		var is_second = reader.ReadUInt32() == 2;
		var length = reader.ReadUInt32();

		if ( is_second )
			reader.BaseStream.Position += SECOND_HEADER;

		End = reader.BaseStream.Position + length;

		while ( ReadText( reader ) is { Length: > 0 } extension )
		{
			while ( ReadText( reader ) is { Length: > 0 } folder )
			{
				while ( ReadText( reader ) is { Length: > 0 } name )
				{
					entries[$"{(folder == NOTHING ? "" : $"{folder}/")}{name}.{extension}"] = ReadEntry( reader );
				}
			}
		}
	}

	// returns where a file is, or null if the package does not have it
	public VpkEntry? Find( string path )
	{
		return entries.TryGetValue( path, out var entry ) ? entry : null;
	}

	private static VpkEntry ReadEntry( BinaryReader reader )
	{
		reader.ReadUInt32();
		var kept = reader.ReadUInt16();
		var archive = reader.ReadUInt16();
		var offset = reader.ReadUInt32();
		var length = reader.ReadUInt32();

		if ( reader.ReadUInt16() != END || length > int.MaxValue )
			throw new InvalidDataException( "malformed vpk entry" );

		return new VpkEntry( archive, offset, (int)length, reader.ReadBytes( kept ) );
	}

	private static string ReadText( BinaryReader reader )
	{
		var text = new StringBuilder();

		while ( reader.ReadByte() is var letter and not 0 )
		{
			text.Append( (char)letter );
		}

		return text.ToString();
	}
}
