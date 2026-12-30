// hides the map's props where they are out of sight, or where its author said they are too far away to matter
public sealed class PropFader : Component
{
	private readonly List<Shown> props = new();
	private readonly List<Shown> fading = new();
	private int seen_version = -1;
	private (Vector3 Eyes, float Zoom, int Count) faded;

	public MapSight Sight { get; set; }

	// starts hiding what shows a prop where that makes no difference
	public void Add( ModelRenderer renderer, BspStaticProp prop )
	{
		var shown = new Shown( renderer, prop.Position, prop.Fade, prop.Leaves.Select( Sight.Collision.GetLeafPart ).ToHashSet() );
		shown.SetSeen( Sight.CanSee( shown.Parts ) );
		props.Add( shown );

		if ( prop.Fade is not null )
			fading.Add( shown );
	}

	protected override void OnPreRender()
	{
		var eyes = Scene.Camera.WorldPosition;
		var zoom = (ServerSession.Lua?.Lua.World.Eyes.FieldOfView ?? PlayerSettings.FieldOfView) / PlayerSettings.FieldOfView;

		// how far away they are only changes as the player moves
		if ( faded != (eyes, zoom, fading.Count) )
		{
			faded = (eyes, zoom, fading.Count);

			foreach ( var prop in fading )
			{
				prop.SetStrength( prop.Fade.Value.GetStrength( prop.Position.Distance( eyes ) * zoom ) );
			}
		}

		if ( seen_version == Sight.Version )
			return;

		seen_version = Sight.Version;

		foreach ( var prop in props )
		{
			prop.SetSeen( Sight.CanSee( prop.Parts ) );
		}
	}

	private sealed class Shown( ModelRenderer renderer, Vector3 position, FadeRange? fade, HashSet<int> parts )
	{
		private float strength = 1;
		private bool is_seen = true;

		public Vector3 Position => position;
		public FadeRange? Fade => fade;
		public HashSet<int> Parts => parts;

		// changes how solid it looks, only when that is something else
		public void SetStrength( float wanted )
		{
			if ( wanted == strength )
				return;

			strength = wanted;
			renderer.Enabled = strength > 0;
			renderer.Tint = Color.White.WithAlpha( strength );
			Show();
		}

		public void SetSeen( bool wanted )
		{
			if ( wanted == is_seen )
				return;

			is_seen = wanted;
			Show();
		}

		// draws it only in sight, which leaves the renderer on as turning that on again takes long
		private void Show()
		{
			if ( renderer.SceneObject.IsValid() )
				renderer.SceneObject.RenderingEnabled = is_seen;
		}
	}
}
