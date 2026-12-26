using System;

// the scripts servers sent before, by the hash of what they say, so any server with the same ones need not send them again
public static class ScriptCache
{
	private const string FOLDER = "gmod/lua";

	// returns a script still packed, or null if it was never sent
	public static byte[] Find( byte[] hash )
	{
		var path = Locate( hash );
		return FileSystem.Data.FileExists( path ) ? FileSystem.Data.ReadAllBytes( path ).ToArray() : null;
	}

	// keeps a packed script, which starts with its hash
	public static void Save( byte[] packed )
	{
		FileSystem.Data.CreateDirectory( FOLDER );
		FileSystem.Data.WriteAllBytes( Locate( packed.AsSpan( 0, LuaFiles.HASH_BYTES ) ), packed );
	}

	private static string Locate( ReadOnlySpan<byte> hash )
	{
		return $"{FOLDER}/{Convert.ToHexString( hash )}.lzma";
	}
}
