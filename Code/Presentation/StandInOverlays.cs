using System;
using System.Globalization;

// a picture of ours to lay over a surface, how wide it is by itself, and whether it takes the colour a map gives for it
public sealed record StandInOverlay( Texture Picture, float Width, bool IsTinted )
{
	public float Height => Width * Picture.Height / Picture.Width;
}

// picks our own pictures to show in place of those maps lay over walls and floors whose files are not here
public static class StandInOverlays
{
	private const string FILE = "stand_ins/overlays.txt";
	private const string PICTURES = "textures/overlays/";
	private const string TINTED = "map";
	private const float ALIKE = 0.1f;

	private sealed record Match( string Word, float Width, bool IsTinted, string[] Pictures );

	private static readonly Lazy<List<Match>> matches = new( () => FileSystem.Mounted.ReadAllText( FILE )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( line => line.Split( ' ' ) )
		.Select( part => new Match( part[0], float.Parse( part[1], CultureInfo.InvariantCulture ), part[2] == TINTED, part[3..] ) )
		.ToList() );

	// returns what to show for a material's name, shaped as nearly as possible like the material if its width by height is known, or null if nothing suits it
	public static StandInOverlay Find( string name, float? shape = null )
	{
		if ( matches.Value.Find( match => name.Contains( match.Word, StringComparison.OrdinalIgnoreCase ) ) is not { } match )
			return null;

		var pictures = match.Pictures.Select( picture => Texture.Load( $"{PICTURES}{picture}.png" ) ).ToList();

		if ( shape is { } wanted )
		{
			var nearest = pictures.Min( picture => GetDifference( picture, wanted ) );
			pictures = pictures.Where( picture => GetDifference( picture, wanted ) < nearest + ALIKE ).ToList();
		}

		return new StandInOverlay( pictures[GetNumber( name ) % pictures.Count], match.Width, match.IsTinted );
	}

	private static float GetDifference( Texture picture, float shape )
	{
		return MathF.Abs( MathF.Log( picture.Width / (picture.Height * shape) ) );
	}

	// returns a number that differs between the variants of a picture and is the same for everyone
	private static int GetNumber( string name )
	{
		return name.ToLowerInvariant().Aggregate( 0, ( sum, letter ) => (sum * 31 + letter) & 0xffff );
	}
}
