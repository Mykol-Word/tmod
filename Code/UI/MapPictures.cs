using System;
using System.Threading.Tasks;

// gmod's pictures of maps, which come with the dedicated server
public sealed class MapPictures
{
	private static readonly string[] PACKAGES = ["garrysmod", "fallbacks"];
	private static readonly Dictionary<string, Texture> all = new();

	private readonly BridgeConnection bridge;

	public MapPictures( BridgeConnection bridge )
	{
		this.bridge = bridge;
	}

	// returns the picture of a map, or null if there is none or it has not been read yet
	public static Texture Find( string map )
	{
		return all.GetValueOrDefault( map );
	}

	// reads the pictures of those maps that have one
	public async Task Load( IEnumerable<string> maps )
	{
		var missing = maps.Where( map => !all.ContainsKey( map ) ).ToList();

		foreach ( var package in PACKAGES )
		{
			if ( missing.Count == 0 )
				return;

			var index = await ReadIndex( package );

			foreach ( var map in missing.ToArray() )
			{
				if ( index.Find( $"maps/thumb/{map}.png" ) is not { Archive: not VpkIndex.OWN } entry )
					continue;

				all[map] = await ReadPicture( $"{package}_{entry.Archive:000}.vpk", entry );
				missing.Remove( map );
			}
		}
	}

	private async Task<VpkIndex> ReadIndex( string package )
	{
		using var data = new System.IO.MemoryStream();
		await bridge.CopyTo( await bridge.Fetch( $"installed/{package}_dir.vpk", null ), data );
		return new VpkIndex( data.ToArray() );
	}

	// pictures are small enough to be in the first piece the bridge sends
	private async Task<Texture> ReadPicture( string archive, VpkEntry entry )
	{
		await bridge.Fetch( $"installed/{archive}", null );
		var data = await bridge.Read( entry.Offset );
		using var picture = Bitmap.CreateFromBytes( [.. entry.Start, .. data.AsSpan( 0, Math.Min( entry.Length, data.Length ) )] );
		return picture?.ToTexture();
	}
}
