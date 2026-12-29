using System;

// draws the pictures particles are made of, with fewer pixels while many of them cover each other
public sealed class StageClouds : SceneCustomObject
{
	private const string LAYER_SHADER = "shaders/cloud_layer.shader";
	private const int CORNERS = 6;

	// how many times the screen may be covered before half the resolution has to do, and then a quarter
	private const float HALF_AFTER = 5;
	private const float QUARTER_AFTER = 25;

	// how far the cover has to fall below that for the resolution to rise again
	private const float SLACK = 0.7f;

	private readonly StageBatches batches = new();
	private readonly RenderAttributes attributes = new();
	private readonly Material layer = Material.FromShader( LAYER_SHADER );
	private readonly Scene scene;
	private float cover;
	private int divider = 1;

	public StageClouds( Scene scene ) : base( scene.SceneWorld )
	{
		this.scene = scene;
	}

	public void Reset()
	{
		batches.Reset();
		cover = 0;
	}

	public void Add( Material material, ReadOnlySpan<StageCorner> corners )
	{
		batches.Add( material, corners );
		var camera = scene.Camera;
		var eyes = camera.WorldPosition;
		var width = 2 * MathF.Tan( camera.FieldOfView.DegreeToRadian() / 2 );
		var screen = width * width * Screen.Height / Screen.Width;

		for ( var i = 0; i + CORNERS <= corners.Length; i += CORNERS )
		{
			var (first, last) = ((Vector3)corners[i].Position, (Vector3)corners[i + 2].Position);
			var area = Vector3.Cross( corners[i + 1].Position - corners[i].Position, corners[i + 2].Position - corners[i].Position ).Length;
			cover += MathF.Min( 1, area / (eyes.DistanceSquared( (first + last) / 2 ) * screen) );
		}
	}

	// chooses the resolution for what was added
	public void Finish()
	{
		var wanted = Choose( cover );

		if ( wanted > divider || Choose( cover / SLACK ) < divider )
			divider = wanted;
	}

	public override void RenderSceneObject()
	{
		if ( batches.IsEmpty )
			return;

		attributes.Set( "PixelSize", divider );

		if ( divider == 1 )
		{
			batches.Draw( attributes );
			return;
		}

		var size = Graphics.Viewport.Size / divider;
		using var clouds = RenderTarget.GetTemporary( (int)MathF.Ceiling( size.x ), (int)MathF.Ceiling( size.y ), ImageFormat.RGBA16161616F, ImageFormat.None );
		var target = Graphics.RenderTarget;
		Graphics.RenderTarget = clouds;
		Graphics.Clear( Color.Transparent, true, false, false );
		batches.Draw( attributes );
		Graphics.RenderTarget = target;
		attributes.Set( "Clouds", clouds.ColorTarget );
		Graphics.Blit( layer, attributes );
	}

	private static int Choose( float cover )
	{
		return cover > QUARTER_AFTER ? 4 : cover > HALF_AFTER ? 2 : 1;
	}
}
