// a model made from a server's files, with what entities refer to by number, gmod's number for each of its materials, and the ones whose colour depends on the entity
public sealed record ContentModel( Model Model, IReadOnlyDictionary<int, SequenceInfo> Sequences, IReadOnlyList<(string Name, int Choices)> BodyGroups, IReadOnlyList<PhyHull> Hulls, MdlDetails Details, IReadOnlyList<int> Textures, IReadOnlyList<string> Coloured )
{
	// surfaces for what the model's own materials cannot show, for each skin by the material's place
	public IReadOnlyList<IReadOnlyDictionary<int, Material>> Repairs { get; init; } = [];

	private bool? is_person;

	// true if it has the skeleton gmod's players share
	public bool IsPerson => is_person ??= BorrowedMotion.Fits( Model );

	private const string TINT = "EntityTint";
	private const string GLOW = "EntityGlow";

	// follows the skin and parts of an entity, with what lua changed
	public void SetLook( ModelRenderer renderer, LuaImages images, LuaEntity entity, IReadOnlyDictionary<int, LuaMaterial> covers = null )
	{
		var skin = (int)EntityApi.GetNumber( entity, "m_nSkin" );
		SetGroup( renderer, skin );
		SetBody( renderer, (int)EntityApi.GetNumber( entity, "m_nBody" ) );

		foreach ( var (group, choice) in entity.BodyGroups )
		{
			if ( group >= 0 && group < BodyGroups.Count && choice >= 0 && choice < BodyGroups[group].Choices )
				renderer.SetBodyGroup( BodyGroups[group].Name, choice );
		}

		for ( var i = 0; i < Textures.Count; i++ )
		{
			var name = EntityApi.GetSubMaterial( images.Lua, entity, Textures[i] );
			var cover = covers?.GetValueOrDefault( Textures[i] ) ?? (name.Length > 0 ? images.Lua.Materials.Find( name ) : images.Lua.Materials.FindRepainted( Details.Materials.ElementAtOrDefault( Textures[i] ) ?? "" ));
			renderer.Materials.SetOverride( i, images.FindSurface( cover ) ?? FindRepair( skin, i ) );
		}

		if ( Coloured.Count > 0 && renderer.SceneObject.IsValid() )
		{
			var (tint, glow) = images.Lua.MaterialProxies.GetColours( images.Lua.Materials.Find( Coloured[0] ), entity );
			renderer.SceneObject.Attributes.Set( TINT, ContentMaterials.ToLinear( tint ) );
			renderer.SceneObject.Attributes.Set( GLOW, ContentMaterials.ToLinear( glow ) );
		}
	}

	// shows one of the model's skins, or the first if it does not have that one
	public void SetSkin( ModelRenderer renderer, int skin )
	{
		SetGroup( renderer, skin );

		for ( var i = 0; i < Textures.Count && Repairs.Count > 0; i++ )
		{
			renderer.Materials.SetOverride( i, FindRepair( skin, i ) );
		}
	}

	private void SetGroup( ModelRenderer renderer, int skin )
	{
		renderer.MaterialGroup = skin > 0 && skin < Model.MaterialGroupCount ? Model.GetMaterialGroupName( skin ) : null;
	}

	private Material FindRepair( int skin, int place )
	{
		return (Repairs.ElementAtOrDefault( skin ) ?? Repairs.FirstOrDefault())?.GetValueOrDefault( place );
	}

	// shows an entity's choice of body groups, which are packed into one number
	public void SetBody( ModelRenderer renderer, int body )
	{
		foreach ( var (name, choices) in BodyGroups )
		{
			if ( choices > 1 )
				renderer.SetBodyGroup( name, body % choices );

			body /= choices;
		}
	}
}
