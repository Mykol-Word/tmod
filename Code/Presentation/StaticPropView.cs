// shows a model that is part of the map, once it has been read
public sealed class StaticPropView : Component
{
	private ContentModel shown;

	public BspStaticProp Prop { get; set; }
	public ServerContent Content { get; set; }
	public MapView Map { get; set; }

	// what hides the prop from far away, or null in the sky's miniature room
	public PropFader Fader { get; set; }

	protected override void OnStart()
	{
		WorldPosition = Prop.Position;
		WorldRotation = Rotation.From( Prop.Angles.X, Prop.Angles.Y, Prop.Angles.Z );

		// maps do not say how large their props are, so only gmod's own can be replaced
		if ( !Content.Models.Has( Prop.Model ) && StandInProps.GetSize( Prop.Model ) is { } size && StandInProps.Show( GameObject, Prop.Model, size ) is { } stand_in )
		{
			Enabled = false;
			MakeSolid( stand_in );
			Fader?.Add( stand_in, Prop );

			if ( Prop.IsSolid && StandInProps.GetSolid( Prop.Model, size ) is { } solid )
				Map.AddPropShape( ConvexShape.FromModelBox( solid.Mins, solid.Maxs, Prop.Position, WorldRotation ) );
		}
	}

	protected override void OnDestroy()
	{
		(Map, Content, shown) = (null, null, null);
	}

	protected override void OnUpdate()
	{
		if ( shown is null && (shown = Content.Models.Find( Prop.Model )) is not null )
			Show();
	}

	// adds the model and what makes it solid
	private void Show()
	{
		Enabled = false;
		var renderer = AddComponent<ModelRenderer>();
		renderer.Model = shown.Model;
		shown.SetSkin( renderer, Prop.Skin );
		MakeSolid( renderer );
		Fader?.Add( renderer, Prop );

		if ( !Prop.IsSolid )
			return;

		foreach ( var hull in shown.Hulls )
		{
			Map.AddPropShape( ConvexShape.FromHull( hull.Corners, hull.Triangles, Prop.Position, WorldRotation, 1 ) );
		}
	}

	// stops players and physics where the map says the prop does
	private void MakeSolid( ModelRenderer renderer )
	{
		if ( Prop.IsSolid )
			renderer.AddComponent<ModelCollider>().Model = renderer.Model;
	}
}
