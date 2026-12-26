using System;

// everything our surface shader needs to look like a source engine material
public sealed class SurfaceLook
{
	// where it is told how much each place on a surface shines
	public enum MaskKind
	{
		None,
		NormalAlpha,
		ColorAlpha,
		Picture
	}

	// what the pattern over a surface's colour does, by source's numbers
	public enum DetailKind
	{
		Multiply2 = 0,
		Add = 1,
		CoverByAlpha = 2,
		Cover = 3,
		CoverWhereClear = 4,
		Glow = 5,
		Multiply = 8
	}

	public const float DULL = 0.85f;
	private const string FLAT = "materials/default/default_normal.tga";
	private const float SHINIEST = 0.15f;
	private const float REFLECTIVE = 0.3f;
	private const float DEFAULT_EXPONENT = 5f;
	private const float SMOOTHEST_EXPONENT = 150f;
	private const float LIGHT_PACKING = 3f;

	// how much of the light from straight ahead the engine reflects by itself
	private const float USUAL_REFLECTION = 0.04f;
	private const float MOST_REFLECTION = 0.5f;

	public Texture Color { get; init; }
	public Texture Normal { get; init; }
	public TextureTransform Place { get; init; } = TextureTransform.Identity;
	public Vector2 Scroll { get; init; }
	public Vector3 Tint { get; init; } = Vector3.One;
	public bool IsTintFromAlpha { get; init; }

	// true if the bumps are the light that comes from each of source's three directions
	public bool IsBumpLight { get; init; }

	// the second layer, if there is one
	public Texture LayerColor { get; init; }
	public Texture LayerNormal { get; init; }
	public Texture LayerMask { get; init; }
	public TextureTransform LayerPlace { get; init; } = TextureTransform.Identity;

	// the pattern over the colour, if there is one
	public Texture Detail { get; init; }
	public TextureTransform DetailPlace { get; init; } = TextureTransform.Identity;
	public float DetailStrength { get; init; } = 1;
	public Vector3 DetailTint { get; init; } = Vector3.One;
	public DetailKind DetailMode { get; init; }

	// how much of what is around it reflects, which is 0 if it does not
	public float Reflection { get; init; }
	public bool IsPhong { get; init; }
	public float PhongExponent { get; init; } = DEFAULT_EXPONENT;
	public MaskKind ShineMask { get; init; }
	public bool IsMaskInverted { get; init; }
	public Texture MaskPicture { get; init; }

	// what the colour glows with where its alpha is white
	public Vector3 Glow { get; init; }

	// gives a material this look
	public void Apply( Material material )
	{
		material.Set( "g_tColor", Color );
		material.Set( "g_tNormal", Normal ?? Texture.Load( FLAT ) );
		material.Set( "g_flNormalPacking", IsBumpLight ? LIGHT_PACKING : 0f );
		SetPlace( material, "Color", Place );
		material.Set( "g_vScroll", Scroll );
		material.Set( "g_vTint", Tint );
		material.Set( "g_flTintFromAlpha", IsTintFromAlpha ? 1f : 0f );
		material.Set( "g_vGlowTint", Glow );
		ApplyShine( material );

		if ( LayerColor is not null )
		{
			material.Set( "g_tColorB", LayerColor );
			material.Set( "g_tNormalB", LayerNormal ?? Texture.Load( FLAT ) );
			material.Set( "g_flNormalPackingB", IsBumpLight && LayerNormal is not null ? LIGHT_PACKING : 0f );
			material.Set( "g_tBlendMask", LayerMask ?? Texture.White );
			material.Set( "g_flHasBlendMask", LayerMask is null ? 0f : 1f );
			SetPlace( material, "Layer", LayerPlace );
			material.SetFeature( "F_USE_BLEND_LAYER", 1 );
		}

		if ( Detail is null )
			return;

		material.Set( "g_tDetail", Detail );
		material.Set( "g_flDetailStrength", DetailStrength );
		material.Set( "g_flDetailMode", (float)DetailMode );
		material.Set( "g_vDetailTint", DetailTint );
		SetPlace( material, "Detail", DetailPlace );
		material.SetFeature( "F_USE_DETAIL", 1 );
	}

	// sets how rough and bright the material is from what source used for highlights and reflections
	private void ApplyShine( Material material )
	{
		var roughness = DULL;

		if ( IsPhong )
			roughness = MathX.Lerp( DULL, SHINIEST, MathF.Sqrt( PhongExponent / SMOOTHEST_EXPONENT ).Clamp( 0, 1 ) );
		else if ( Reflection > 0 )
			roughness = REFLECTIVE;

		// source has no shine at all on what does not ask for it
		var strength = MathF.Max( Reflection.Clamp( 0, MOST_REFLECTION ) / USUAL_REFLECTION, IsPhong ? 1 : 0 );
		material.Set( "g_flRoughnessDull", roughness );
		material.Set( "g_flRoughnessShiny", roughness );
		material.Set( "g_flShineStrength", strength );
		material.Set( "g_flShineFromMask", 1f );
		material.Set( "g_flShineSource", (float)ShineMask );
		material.Set( "g_flShineInverted", IsMaskInverted ? 1f : 0f );
		material.Set( "g_tShineMask", MaskPicture ?? Texture.White );
	}

	private static void SetPlace( Material material, string name, TextureTransform place )
	{
		material.Set( $"g_v{name}U", new Vector4( place.U.X, place.U.Y, place.U.Z, 0 ) );
		material.Set( $"g_v{name}V", new Vector4( place.V.X, place.V.Y, place.V.Z, 0 ) );
	}
}
