// picks clothes for the people standing in for gmod's characters
public static class Outfits
{
	private const string FOLDER = "models/citizen_clothes/";

	private static readonly string[] COMMON =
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

	// returns clothes that are always the same for the same seed
	public static ClothingContainer Create( int seed )
	{
		var random = new System.Random( seed );
		var outfit = new ClothingContainer();
		var picks = new[] { TOPS, BOTTOMS, HAIR }.Select( choices => choices[random.Next( choices.Length )] );

		foreach ( var path in COMMON.Concat( picks ) )
		{
			outfit.Add( ResourceLibrary.Get<Clothing>( $"{FOLDER}{path}.clothing" ) );
		}

		return outfit;
	}
}
