using System;
using System.Globalization;
using System.IO;

// the workshop addons that are here, shared by all servers
public static class StoredAddons
{
	public const string FOLDER = "gmod/workshop";
	public const string PACKAGE = ".gma";

	// returns where a version of an addon is kept
	public static string Locate( ulong id, uint version )
	{
		return $"{FOLDER}/{id}_{version}{PACKAGE}";
	}

	// returns which version of an addon is here, or 0 if there is none or it was cut off by the game closing
	public static uint GetVersion( ulong id )
	{
		if ( !FileSystem.Data.DirectoryExists( FOLDER ) )
			return 0;

		foreach ( var file in FileSystem.Data.FindFile( FOLDER, $"{id}_*{PACKAGE}" ) )
		{
			if ( uint.TryParse( file[$"{id}_".Length..^PACKAGE.Length], NumberStyles.None, CultureInfo.InvariantCulture, out var version ) && IsWhole( $"{FOLDER}/{file}" ) )
				return version;
		}

		return 0;
	}

	// deletes every version of an addon
	public static void Delete( ulong id )
	{
		foreach ( var file in FileSystem.Data.FindFile( FOLDER, $"{id}_*" ).ToList() )
		{
			FileSystem.Data.DeleteFile( $"{FOLDER}/{file}" );
		}
	}

	private static bool IsWhole( string path )
	{
		try
		{
			using var addon = new GmaArchive( FileSystem.Data.OpenRead( path ) );
			return true;
		}
		catch ( Exception error ) when ( error is InvalidDataException or EndOfStreamException )
		{
			Log.Info( $"getting {path} again: {error.Message}" );
			return false;
		}
	}
}
