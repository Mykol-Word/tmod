using System;
using System.Threading.Tasks;

// everything that was downloaded for playing on servers, which can all be downloaded again
public static class StoredDownloads
{
	private static readonly string[] FOLDERS = ["gmod/workshop", "gmod/downloads", "gmod/maps", "gmod/lua", "gmod/light"];

	// returns how many bytes the downloads take up
	public static Task<long> Measure()
	{
		return GameTask.RunInThreadAsync( () => FOLDERS.Where( FileSystem.Data.DirectoryExists ).Sum( folder => FileSystem.Data.FindFile( folder, "*", true ).Sum( file => FileSystem.Data.FileSize( $"{folder}/{file}" ) ) ) );
	}

	// deletes all downloads, which must not happen while on a server that uses them
	public static Task Delete()
	{
		return GameTask.RunInThreadAsync( () => FOLDERS.Where( FileSystem.Data.DirectoryExists ).ToList().ForEach( DeleteFolder ) );
	}

	// deletes a folder, leaving files that are still in use
	private static void DeleteFolder( string folder )
	{
		foreach ( var file in FileSystem.Data.FindFile( folder, "*", true ).ToList() )
		{
			try
			{
				FileSystem.Data.DeleteFile( $"{folder}/{file}" );
			}
			catch ( Exception error )
			{
				Log.Warning( $"could not delete {folder}/{file}: {error.Message}" );
			}
		}
	}
}
