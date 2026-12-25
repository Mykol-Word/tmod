using System;
using System.IO;

// keeps the light worked out for maps on disk, as it takes a while and is always the same
public static class LightStore
{
	private const string FOLDER = "gmod/light";

	// changes whenever the light is worked out in another way
	private const int VERSION = 3;

	// returns the name a map's light goes by, which is another once the map changes
	public static string GetKey( byte[] map )
	{
		return $"{Sandbox.Utility.Crc64.FromBytes( map ):x16}_{VERSION}";
	}

	// returns the pieces a map's light was stored in, or null if it is not here
	public static List<byte[]> Read( string key )
	{
		var path = Locate( key );

		if ( !FileSystem.Data.FileExists( path ) )
			return null;

		using var reader = new BinaryReader( new MemoryStream( FileSystem.Data.ReadAllBytes( path ).ToArray() ) );
		var pieces = new List<byte[]>();

		while ( reader.BaseStream.Position < reader.BaseStream.Length )
		{
			pieces.Add( reader.ReadBytes( reader.ReadInt32() ) );
		}

		return pieces;
	}

	// stores a map's light, and removes any that was worked out in an older way
	public static void Write( string key, IEnumerable<byte[]> pieces )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );

		foreach ( var piece in pieces )
		{
			writer.Write( piece.Length );
			writer.Write( piece );
		}

		FileSystem.Data.CreateDirectory( FOLDER );
		FileSystem.Data.WriteAllBytes( Locate( key ), stream.ToArray() );

		foreach ( var file in FileSystem.Data.FindFile( FOLDER, "*.bin" ).Where( file => !file.EndsWith( $"_{VERSION}.bin" ) ).ToList() )
		{
			FileSystem.Data.DeleteFile( $"{FOLDER}/{file}" );
		}
	}

	private static string Locate( string key )
	{
		return $"{FOLDER}/{key}.bin";
	}
}
