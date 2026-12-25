// hides the map's props where its author said they are too far away to matter
public sealed class PropFader : Component
{
	private readonly List<Shown> props = new();

	// starts fading what shows a prop, if the map wants it to
	public void Add( ModelRenderer renderer, BspStaticProp prop )
	{
		if ( prop.Fade is { } fade )
			props.Add( new Shown( renderer, prop.Position, fade ) );
	}

	protected override void OnPreRender()
	{
		var eyes = Scene.Camera.WorldPosition;
		var zoom = (ServerSession.Lua?.Lua.World.Eyes.FieldOfView ?? PlayerSettings.FieldOfView) / PlayerSettings.FieldOfView;

		foreach ( var prop in props )
		{
			prop.Update( prop.Fade.GetStrength( prop.Position.Distance( eyes ) * zoom ) );
		}
	}

	private sealed class Shown( ModelRenderer renderer, Vector3 position, FadeRange fade )
	{
		private float strength = 1;

		public Vector3 Position => position;
		public FadeRange Fade => fade;

		// changes the renderer only when its strength does
		public void Update( float wanted )
		{
			if ( wanted == strength )
				return;

			strength = wanted;
			renderer.Enabled = strength > 0;
			renderer.Tint = Color.White.WithAlpha( strength );
		}
	}
}
