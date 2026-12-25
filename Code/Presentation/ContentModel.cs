// a model made from a server's files, with what entities refer to by number, and gmod's number for each of its materials
public sealed record ContentModel( Model Model, IReadOnlyDictionary<int, SequenceInfo> Sequences, IReadOnlyList<(string Name, int Choices)> BodyGroups, IReadOnlyList<PhyHull> Hulls, MdlDetails Details, IReadOnlyList<int> Textures )
{
	// follows the skin and parts of an entity, with what lua changed
	public void SetLook( ModelRenderer renderer, LuaImages images, LuaEntity entity )
	{
		var skin = (int)EntityApi.GetNumber( entity, "m_nSkin" );
		renderer.MaterialGroup = skin > 0 && skin < Model.MaterialGroupCount ? Model.GetMaterialGroupName( skin ) : null;
		SetBody( renderer, (int)EntityApi.GetNumber( entity, "m_nBody" ) );

		foreach ( var (group, choice) in entity.BodyGroups )
		{
			if ( group >= 0 && group < BodyGroups.Count && choice >= 0 && choice < BodyGroups[group].Choices )
				renderer.SetBodyGroup( BodyGroups[group].Name, choice );
		}

		for ( var i = 0; i < Textures.Count; i++ )
		{
			var name = EntityApi.GetSubMaterial( images.Lua, entity, Textures[i] );
			renderer.Materials.SetOverride( i, name.Length > 0 ? images.FindSurface( images.Lua.Materials.Find( name ) ) : null );
		}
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
