using System;

// picks clothes for the people standing in for gmod's characters
public static class Outfits
{
	private const string PEOPLE = "stand_ins/people.txt";
	private const string FOLDER = "models/citizen_clothes/";

	private static readonly string[] SHOES =
	{
		"shoes/trainers/trainers"
	};

	private static readonly string[] TOPS =
	{
		"shirt/flannel_shirt/flannel_shirt", "shirt/flannel_shirt/variations/blue_shirt/blue_shirt", "shirt/polo_shirt/polo_shirt_white", "shirt/tshirt/tshirt"
	};

	private static readonly string[] BOTTOMS =
	{
		"trousers/jeans/jeans", "trousers/jeans/jeans_black", "trousers/cargopants/brown_cargo_pants", "trousers/loosejeans/loose_jeans"
	};

	private static readonly string[] HAIR =
	{
		"hair/hair_shortscruffy/hair_shortscruffy_brown", "hair/hair_slickedback/hair_slickedback", "hair/hair_thinning_short/thinning_short", "hair/hair_short_dreadlocks/short_dreadlocks"
	};

	private static readonly Lazy<List<string[]>> people = new( () => FileSystem.Mounted.ReadAllText( PEOPLE )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( line => line.Split( ' ' ) )
		.ToList() );

	// returns clothes that resemble a gmod character, or some that are always the same for the same seed
	public static ClothingContainer Create( string model, int seed )
	{
		var random = new Random( seed );
		var known = people.Value.Find( part => model.Contains( part[0], StringComparison.OrdinalIgnoreCase ) );
		var picks = known?.Skip( 1 ) ?? new[] { SHOES, TOPS, BOTTOMS, HAIR }.Select( choices => FOLDER + choices[random.Next( choices.Length )] );
		var outfit = new ClothingContainer();

		foreach ( var path in picks )
		{
			if ( ResourceLibrary.Get<Clothing>( $"{path}.clothing" ) is { } clothing )
				outfit.Add( clothing );
			else
				Log.Warning( $"clothing not found: {path}" );
		}

		return outfit;
	}
}
