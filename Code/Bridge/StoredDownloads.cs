using System;
using System.IO;
using System.Threading.Tasks;

public enum StoredKind
{
	Addon,
	Server,
	Map,
	Other
}

// something that was downloaded or worked out for playing, with the files and folders it consists of
public sealed record StoredItem( StoredKind Kind, string Name, string About, long Size, IReadOnlyList<string> Places );

// everything that was downloaded for playing on servers, which can all be downloaded again
public static class StoredDownloads
{
	private const string SERVERS = "gmod/downloads";
	private const string MAPS = "gmod/maps";
	private const string SCRIPTS = "gmod/lua";
	private const string LIGHT = "gmod/light";

	// returns all downloads, largest first
	public static Task<List<StoredItem>> List()
	{
		return GameTask.RunInThreadAsync( () => ListAddons().Concat( ListServers() ).Concat( ListMaps() ).Concat( ListOther() ).OrderByDescending( item => item.Size ).ToList() );
	}

	// deletes some downloads, which must not happen while on a server that uses them
	public static Task Delete( IReadOnlyList<StoredItem> items )
	{
		return GameTask.RunInThreadAsync( () => items.SelectMany( item => item.Places ).ToList().ForEach( DeletePlace ) );
	}

	private static IEnumerable<StoredItem> ListAddons()
	{
		return FindFiles( StoredAddons.FOLDER ).GroupBy( file => file.Split( '_' )[0] ).Select( files =>
		{
			var places = files.Select( file => $"{StoredAddons.FOLDER}/{file}" ).ToList();
			return new StoredItem( StoredKind.Addon, ReadName( places.Find( place => place.EndsWith( StoredAddons.PACKAGE ) ) ) ?? "Unfinished download", files.Key, places.Sum( FileSystem.Data.FileSize ), places );
		} );
	}

	private static IEnumerable<StoredItem> ListServers()
	{
		return DownloadCache.Folders.Select( folder =>
		{
			var address = Path.GetFileName( folder ).Replace( '_', ':' );
			return new StoredItem( StoredKind.Server, LuaText.FromBytes( KnownServers.GetName( address ) ), address, Measure( folder ), [folder] );
		} );
	}

	private static IEnumerable<StoredItem> ListMaps()
	{
		return FindFiles( MAPS ).Select( file => new StoredItem( StoredKind.Map, Path.GetFileNameWithoutExtension( file ), "Used by several servers", FileSystem.Data.FileSize( $"{MAPS}/{file}" ), [$"{MAPS}/{file}"] ) );
	}

	private static IEnumerable<StoredItem> ListOther()
	{
		return new[] { new StoredItem( StoredKind.Other, "Scripts", "Sent by servers", Measure( SCRIPTS ), [SCRIPTS] ), new StoredItem( StoredKind.Other, "Map lighting", "Makes maps load faster", Measure( LIGHT ), [LIGHT] ) }.Where( item => item.Size > 0 );
	}

	// returns what an addon calls itself, or null if it cannot be read
	private static string ReadName( string place )
	{
		if ( place is null )
			return null;

		try
		{
			using var contents = FileSystem.Data.OpenRead( place );
			return LuaText.FromBytes( GmaArchive.ReadName( contents ) );
		}
		catch ( Exception error ) when ( error is InvalidDataException or EndOfStreamException )
		{
			return null;
		}
	}

	private static List<string> FindFiles( string folder )
	{
		return FileSystem.Data.DirectoryExists( folder ) ? FileSystem.Data.FindFile( folder, "*", true ).ToList() : [];
	}

	private static long Measure( string folder )
	{
		return FindFiles( folder ).Sum( file => FileSystem.Data.FileSize( $"{folder}/{file}" ) );
	}

	// deletes a file or a folder, leaving what is still in use
	private static void DeletePlace( string place )
	{
		try
		{
			if ( FileSystem.Data.DirectoryExists( place ) )
				FileSystem.Data.DeleteDirectory( place, true );
			else
				FileSystem.Data.DeleteFile( place );
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not delete {place}: {error.Message}" );
		}
	}
}
