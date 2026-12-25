using System;

// keeps the light worked out for maps on disk, as it takes a while and is always the same
public static class LightStore
{
	private const string FOLDER = "gmod/light";

	// changes whenever the light is worked out in another way
	private const int VERSION = 1;

	// returns the name a map's light goes by, which is another once the map changes
	public static string GetKey( byte[] map )
	{
		return $"{Sandbox.Utility.Crc64.FromBytes( map ):x16}_{VERSION}";
	}

	// returns the light on a map's surfaces and in its space, or null if none of these sizes is here
	public static (byte[] Surfaces, byte[] Space)? Read( string key, int surfaces, int space )
	{
		var path = Locate( key );

		if ( !FileSystem.Data.FileExists( path ) || FileSystem.Data.FileSize( path ) != surfaces + space )
			return null;

		var contents = FileSystem.Data.ReadAllBytes( path );
		return (contents[..surfaces].ToArray(), contents[surfaces..].ToArray());
	}

	// stores a map's light
	public static void Write( string key, byte[] surfaces, byte[] space )
	{
		FileSystem.Data.CreateDirectory( FOLDER );
		FileSystem.Data.WriteAllBytes( Locate( key ), [.. surfaces, .. space] );
	}

	private static string Locate( string key )
	{
		return $"{FOLDER}/{key}.bin";
	}
}
