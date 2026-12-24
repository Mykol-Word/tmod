// shows a model that is part of the map, once it has been read
public sealed class StaticPropView : Component
{
	private ContentModel shown;

	public BspStaticProp Prop { get; set; }
	public ServerContent Content { get; set; }

	protected override void OnStart()
	{
		WorldPosition = Prop.Position;
		WorldRotation = Rotation.From( Prop.Angles.X, Prop.Angles.Y, Prop.Angles.Z );

		if ( !Content.Files.Contains( Prop.Model ) && StandIn.FindProp( Prop.Model ) is { } path )
			Show( Model.Load( path ) );
	}

	protected override void OnUpdate()
	{
		if ( shown is null && (shown = Content.Models.Find( Prop.Model )) is not null )
			Show( shown.Model );
	}

	// adds the model and what makes it solid
	private void Show( Model model )
	{
		var renderer = AddComponent<ModelRenderer>();
		renderer.Model = model;

		if ( Prop.Skin > 0 && Prop.Skin < model.MaterialGroupCount )
			renderer.MaterialGroup = model.GetMaterialGroupName( Prop.Skin );

		if ( Prop.IsSolid )
			AddComponent<ModelCollider>().Model = model;
	}
}
