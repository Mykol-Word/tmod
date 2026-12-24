using System;
using System.IO;
using System.Security.Cryptography;

// the client side lua a server has sent, by path
public sealed class LuaFiles
{
	private const int HASH_BYTES = 32;

	private readonly Dictionary<string, byte[]> files = new( StringComparer.OrdinalIgnoreCase );

	public IReadOnlyDictionary<string, byte[]> Files => files;

	// unpacks one file as the server sends it, throwing if it is damaged
	public void Add( string path, byte[] packed )
	{
		if ( packed.Length <= HASH_BYTES )
			throw new InvalidDataException( $"{path} has no contents" );

		var hash = packed.AsSpan( 0, HASH_BYTES );
		var contents = Lzma.Decompress( packed.AsSpan( HASH_BYTES ).ToArray() );

		if ( !hash.SequenceEqual( SHA256.HashData( contents ) ) )
			throw new InvalidDataException( $"{path} does not match its hash" );

		// the server hashes and sends a closing zero byte that is not part of the file
		Set( path, contents.AsSpan( 0, contents.Length - 1 ).ToArray() );
	}

	// adds a file that is not packed
	public void Set( string path, byte[] contents )
	{
		files[path] = contents;
	}
}
