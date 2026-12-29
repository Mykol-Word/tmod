// cuts parts of models off along planes
public sealed class ModelCut
{
	private const string PLANE = "CutPlane";
	private const string ALPHA_TEST = "F_USE_ALPHA_TEST";
	private static readonly string[] SEE_THROUGH = [ALPHA_TEST, "F_USE_TRANSLUCENT", "F_USE_ADDITIVE_BLEND"];

	private readonly Dictionary<Material, Material> copies = new();
	private readonly Dictionary<Material, Material> originals = new();

	// shows only the side of a plane its normal points to, or all of the model if there is no plane
	public void Apply( ModelRenderer renderer, StageCut? cut )
	{
		if ( !renderer.SceneObject.IsValid() )
			return;

		if ( cut is { } plane )
		{
			renderer.SceneObject.Attributes.Set( PLANE, new Vector4( (Vector3)plane.Normal, plane.Distance ) );
			Cut( renderer );
		}
		else if ( originals.Count > 0 )
		{
			Restore( renderer );
		}
	}

	private void Cut( ModelRenderer renderer )
	{
		if ( renderer.MaterialOverride is { } whole )
		{
			renderer.MaterialOverride = GetCopy( whole );
			return;
		}

		for ( var i = 0; i < renderer.Materials.Count; i++ )
		{
			if ( (renderer.Materials.GetOverride( i ) ?? renderer.Materials.GetOriginal( i )) is { } material )
				renderer.Materials.SetOverride( i, GetCopy( material ) );
		}
	}

	private void Restore( ModelRenderer renderer )
	{
		for ( var i = 0; i < renderer.Materials.Count; i++ )
		{
			if ( renderer.Materials.GetOverride( i ) is { } material && originals.TryGetValue( material, out var original ) )
				renderer.Materials.SetOverride( i, original );
		}
	}

	// returns the same material in a form that can be cut
	private Material GetCopy( Material material )
	{
		if ( originals.ContainsKey( material ) )
			return material;

		if ( copies.TryGetValue( material, out var known ) )
			return known;

		var copy = copies[material] = material.CreateCopy( $"cut {material.Name}" );
		originals[copy] = material;

		// only what can have holes can have a part missing
		if ( SEE_THROUGH.All( feature => material.GetFeature( feature ) == 0 ) )
		{
			copy.SetFeature( ALPHA_TEST, 1 );
			copy.Set( "g_flSolidUntilCut", 1 );
		}

		SourceSurface.LightByPlace( copy );
		return copy;
	}
}
