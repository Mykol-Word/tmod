using System;
using System.IO;
using System.Text;

// a gmod addon package
public sealed class GmaArchive : IContentSource, IDisposable
{
	private const uint MAGIC = 0x44414d47;
	private const int NEWEST_VERSION = 3;

	private readonly record struct Entry( long Offset, long Length );

	private readonly Stream data;
	private readonly Dictionary<string, Entry> entries = new( StringComparer.OrdinalIgnoreCase );

	public string Name { get; }
	public IEnumerable<string> Files => entries.Keys;

	// reads the file list of an uncompressed gma, throwing if it is malformed
	public GmaArchive( Stream data )
	{
		this.data = data;
		var reader = new BinaryReader( data );
		Name = ReadHeader( reader );
		ReadEntries( reader );
	}

	// returns an addon's name without reading its file list, throwing if it is malformed
	public static string ReadName( Stream data )
	{
		return ReadHeader( new BinaryReader( data ) );
	}

	// reads everything before the file list and returns the name in it
	private static string ReadHeader( BinaryReader reader )
	{
		if ( reader.ReadUInt32() != MAGIC )
			throw new InvalidDataException( "not a gma" );

		var version = reader.ReadByte();

		if ( version < 1 || version > NEWEST_VERSION )
			throw new InvalidDataException( $"unknown gma version {version}" );

		reader.ReadUInt64();
		reader.ReadUInt64();

		if ( version > 1 )
		{
			while ( ReadString( reader ) != "" )
			{
			}
		}

		var name = ReadString( reader );
		ReadString( reader );
		ReadString( reader );
		reader.ReadInt32();
		return name;
	}

	// returns true if the addon has a file at this path
	public bool Contains( string path )
	{
		return entries.ContainsKey( path );
	}

	// returns the contents of a file listed in the addon
	public byte[] Read( string path )
	{
		var entry = entries[path];
		var contents = new byte[entry.Length];

		// models are read on several threads
		lock ( entries )
		{
			data.Position = entry.Offset;
			data.ReadExactly( contents );
		}

		return contents;
	}

	// returns the whole addon as one file
	public byte[] ReadAll()
	{
		var contents = new byte[data.Length];

		lock ( entries )
		{
			data.Position = 0;
			data.ReadExactly( contents );
		}

		return contents;
	}

	// closes the addon's file
	public void Dispose()
	{
		data.Dispose();
	}

	// fills the file list, whose contents follow it in the same order
	private void ReadEntries( BinaryReader reader )
	{
		var listed = new List<(string Path, long Length)>();
		var stream = reader.BaseStream;

		while ( reader.ReadUInt32() != 0 )
		{
			var path = ReadString( reader ).Replace( '\\', '/' );
			var length = reader.ReadInt64();
			reader.ReadUInt32();

			if ( !IsSafe( path ) || length < 0 || length > stream.Length )
				throw new InvalidDataException( $"bad gma entry {path}" );

			listed.Add( (path, length) );
		}

		var offset = stream.Position;

		foreach ( var file in listed )
		{
			if ( offset + file.Length > stream.Length )
				throw new InvalidDataException( $"gma ends inside {file.Path}" );

			entries[file.Path] = new Entry( offset, file.Length );
			offset += file.Length;
		}
	}

	// returns false for paths that could leave the addon's folder
	private static bool IsSafe( string path )
	{
		return !path.Contains( ':' ) && path.Split( '/' ).All( part => part != "" && part != "." && part != ".." );
	}

	// returns the text up to the next zero byte
	private static string ReadString( BinaryReader reader )
	{
		var bytes = new List<byte>();

		while ( true )
		{
			var next = reader.ReadByte();

			if ( next == 0 )
				return Encoding.UTF8.GetString( bytes.ToArray() );

			bytes.Add( next );
		}
	}
}
