using System;
using System.IO;
using Vector = System.Numerics.Vector3;

// a box of a light texture that lamps which flicker or get switched shine on, with the light of each of their styles apart
public sealed class LightPart
{
	private const int MOST_SIDE = 8192;
	private const float LEAST_LIGHT = 0.02f;

	public (int X, int Y, int Z) Place { get; }
	public (int X, int Y, int Z) Size { get; }
	public Dictionary<int, Vector[]> Layers { get; } = new();

	// the light of everything else, once it is known
	public Vector[] Steady { get; set; }

	public int Count => Size.X * Size.Y * Size.Z;

	public LightPart( (int X, int Y, int Z) place, (int X, int Y, int Z) size )
	{
		Place = place;
		Size = size;
	}

	// returns the light of a style, which starts dark
	public Vector[] GetLayer( int style )
	{
		return Layers.TryGetValue( style, out var layer ) ? layer : Layers[style] = new Vector[Count];
	}

	// forgets the styles that are too weak to be seen
	public void RemoveWeak()
	{
		foreach ( var (style, _) in Layers.Where( layer => layer.Value.All( light => light.X + light.Y + light.Z < LEAST_LIGHT ) ).ToList() )
		{
			Layers.Remove( style );
		}
	}

	// takes the steady light from the pixels of the whole texture, whose rows and slices have the given sizes
	public void ReadSteady( ReadOnlySpan<byte> pixels, int width, int height )
	{
		Steady = new Vector[Count];

		for ( var i = 0; i < Count; i++ )
		{
			var (x, y, z) = (Place.X + i % Size.X, Place.Y + i / Size.X % Size.Y, Place.Z + i / Size.X / Size.Y);
			Steady[i] = LightPixels.Read( pixels, (z * height + y) * width + x );
		}
	}

	// returns the pixels of the box when each style is as bright as given
	public byte[] Mix( IReadOnlyList<float> brightness )
	{
		var light = Steady.ToArray();

		foreach ( var (style, layer) in Layers )
		{
			var share = brightness[style];

			for ( var i = 0; i < light.Length && share > 0; i++ )
			{
				light[i] += layer[i] * share;
			}
		}

		return LightPixels.Pack( light );
	}

	// puts the pixels of the box where it is in the whole texture, whose rows and slices have the given sizes
	public void Put( byte[] mixed, byte[] pixels, int width, int height )
	{
		var row = Size.X * LightPixels.SIZE;

		for ( var i = 0; i < Size.Y * Size.Z; i++ )
		{
			var (y, z) = (Place.Y + i % Size.Y, Place.Z + i / Size.Y);
			mixed.AsSpan( i * row, row ).CopyTo( pixels.AsSpan( ((z * height + y) * width + Place.X) * LightPixels.SIZE, row ) );
		}
	}

	// writes parts without their steady light
	public static byte[] Write( IReadOnlyCollection<LightPart> parts )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );

		foreach ( var part in parts )
		{
			foreach ( var side in new[] { part.Place.X, part.Place.Y, part.Place.Z, part.Size.X, part.Size.Y, part.Size.Z, part.Layers.Count } )
			{
				writer.Write( side );
			}

			foreach ( var (style, layer) in part.Layers )
			{
				writer.Write( style );
				writer.Write( LightPixels.Pack( layer ) );
			}
		}

		return stream.ToArray();
	}

	// returns the parts that were written, throwing if they are malformed
	public static List<LightPart> ReadAll( byte[] contents )
	{
		using var stream = new MemoryStream( contents );
		using var reader = new BinaryReader( stream );
		var parts = new List<LightPart>();

		while ( stream.Position < stream.Length )
		{
			var part = new LightPart( ReadSides( reader ), ReadSides( reader ) );
			var layers = reader.ReadInt32();

			for ( var i = 0; i < layers; i++ )
			{
				var layer = part.GetLayer( reader.ReadInt32() );
				var pixels = reader.ReadBytes( layer.Length * LightPixels.SIZE );

				for ( var j = 0; j < layer.Length; j++ )
				{
					layer[j] = LightPixels.Read( pixels, j );
				}
			}

			parts.Add( part );
		}

		return parts;
	}

	private static (int X, int Y, int Z) ReadSides( BinaryReader reader )
	{
		var sides = (X: reader.ReadInt32(), Y: reader.ReadInt32(), Z: reader.ReadInt32());

		if ( sides.X is < 0 or > MOST_SIDE || sides.Y is < 0 or > MOST_SIDE || sides.Z is < 0 or > MOST_SIDE )
			throw new InvalidDataException( "bad light" );

		return sides;
	}
}
