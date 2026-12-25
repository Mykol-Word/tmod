using System;

/// <summary>
/// Shows how hard the physgun is working on its screen.
/// </summary>
public sealed class PhysgunScreen : ScreenWeapon
{
	const float PowerMinDistance = 64f;
	const float PowerMaxDistance = 512f;
	const float PowerMinFraction = 0.5f;
	const float PowerMaxFraction = 1f;

	protected override string ScreenMaterialName => "v_physgun_display";
	protected override string ScreenMaterialPath => "weapons/physgun/physgun-screen.vmat";
	protected override float ScreenRefreshInterval => 0.1f;
	protected override Vector2Int ScreenTextureSize => new Vector2Int( 80, 80 );

	/// <summary>
	/// True while the beam holds something, and how far away and fast that is.
	/// </summary>
	public bool IsHolding { get; set; }
	public float HeldDistance { get; set; }
	public float HeldSpeed { get; set; }
	public bool IsPulling { get; set; }
	public bool IsSpinning { get; set; }
	public Color BeamColour { get; set; } = Physgun.DefaultBeamColor;

	protected override void OnUpdate()
	{
		UpdateScreenGraph();
		UpdateViewmodelScreen();
	}

	/// <summary>
	/// A physgun colour for the screen and crosshair, which show it as it is: HDR ones are brought down to fit
	/// </summary>
	static Color FitToScreen( Color color )
	{
		var brightness = MathF.Max( 1f, MathF.Max( color.r, MathF.Max( color.g, color.b ) ) );
		return (color * (1f / brightness)).WithAlpha( 1 );
	}

	static Vector4 ScreenColor( Color color )
	{
		var fit = FitToScreen( color );
		return new Vector4( fit.r, fit.g, fit.b, 1f );
	}

	private const int GraphSamples = 128;
	private float[] _graph1 = new float[GraphSamples];
	private float[] _graph2 = new float[GraphSamples];
	private float[] _graph3 = new float[GraphSamples];
	private int _graphCursor;
	private float _graphTimer;
	private const float GraphInterval = 0.02f;

	private float _plotValue1;
	private float _plotValue2;
	private float _plotValue3;

	private Texture _graphTexture;
	private byte[] _graphPixels = new byte[GraphSamples * 4]; // RGBA8

	/// <summary>
	/// Draws the power meter and channel labels on the viewmodel screen.
	/// </summary>
	protected override void DrawScreenContent( Rect rect, Painter paint )
	{
		using var state = paint.Scope();
		paint.BlendMode = BlendMode.Lighten;
		paint.Stroke = Stroke.None;

		var w = rect.Width;
		var h = rect.Height;
		var padX = w * 0.05f;
		var padY = h * 0.15f;

		var barWidthFraction = 0.55f;
		var barHeightFraction = 0.1f;

		var barW = w * barWidthFraction;
		var barH = h * barHeightFraction;
		var barX = rect.Left + padX;
		var barY = rect.Top + padY;

		var borderColor = new Color( 0.5f, 0.5f, 0.5f );

		// Fill bar
		var fillFraction = MathF.Max( _plotValue1, _plotValue2 );
		var normalized = fillFraction.LerpInverse( 0.1f, 0.8f );
		var fillWidth = barW * normalized;
		if ( fillWidth > 0f )
		{
			paint.Fill = new Color( 1, 1, 1, 0.8f );
			paint.Rect( new Rect( barX, barY, fillWidth, barH ) );
		}

		// Bar outline
		paint.Fill = Fill.None;
		paint.Stroke = Stroke.Solid( borderColor, 1f );
		paint.Rect( new Rect( barX, barY, barW, barH ) );

		// Percentage label
		var percent = (int)(normalized * 100f);
		paint.TextStyle = new TextStyle( HudStyle.Font, h * 0.135f, Color.White )
		{
			FontWeight = 100,
			Alignment = TextFlag.LeftCenter | TextFlag.SingleLine
		};
		paint.Text( percent.ToString(), new Rect( barX + barW + padX, barY, w - barW - padX * 3f, barH ) );

		// Channel / voltage row
		var rowY = barY + barH + padY;
		paint.TextStyle = paint.TextStyle with
		{
			FontSize = h * 0.14f,
			FontWeight = 400,
			Color = new Color( 0f, 1f, 0f )
		};

		var rowHeight = paint.MeasureText( "Ch2 731v" ).y;
		var rowTop = rowY - rowHeight * 0.5f;
		paint.Text( "Ch2", new Rect( barX, rowTop, w * 0.45f, rowHeight ) );
		paint.Text( "731v", new Rect( barX + w * 0.45f, rowTop, w * 0.45f, rowHeight ) );
	}

	private float _spinIntensity;

	private TimeSince _lastGraphUpdate;

	private void UpdateScreenGraph()
	{
		var active1 = IsHolding;
		var active2 = IsPulling;
		var active3 = IsSpinning;

		var distancePower = 1f;
		if ( active1 )
		{
			var range = PowerMaxDistance - PowerMinDistance;
			var fraction = PowerMaxFraction - PowerMinFraction;
			distancePower = ((HeldDistance - PowerMinDistance) / range * fraction + PowerMinFraction).Clamp( PowerMinFraction, PowerMaxFraction );
		}

		// Track rotation intensity from analog look input
		if ( active3 )
		{
			var look = Input.AnalogLook;
			var rotationMagnitude = MathF.Sqrt( look.pitch * look.pitch + look.yaw * look.yaw + look.roll * look.roll );
			var rotationPower = (rotationMagnitude / 5f).Clamp( 0f, 1f );
			_spinIntensity = _spinIntensity.LerpTo( 0.2f + rotationPower * 0.6f, Time.Delta * 15f );
		}
		else
		{
			_spinIntensity = _spinIntensity.LerpTo( 0f, Time.Delta * 10f );
		}

		var target1 = active1 ? (0.8f * distancePower) + Random.Shared.Float( -0.05f, 0.05f ) : 0.1f + Random.Shared.Float( -0.02f, 0.02f );

		// Held object velocity increases graph power on channel 1
		if ( active1 )
		{
			var velocityPower = (HeldSpeed / 500f).Clamp( 0f, 0.5f );
			target1 += velocityPower;
		}
		var target2 = active2 ? 0.8f + Random.Shared.Float( -0.05f, 0.05f ) : 0.1f + Random.Shared.Float( -0.02f, 0.02f );
		var target3 = active3 ? _spinIntensity + Random.Shared.Float( -0.03f, 0.03f ) : 0.1f + Random.Shared.Float( -0.02f, 0.02f );
		_plotValue1 = _plotValue1.LerpTo( target1, Time.Delta * 10f );
		_plotValue2 = _plotValue2.LerpTo( target2, Time.Delta * 10f );
		_plotValue3 = _plotValue3.LerpTo( target3, Time.Delta * 10f );

		_graphTimer += Time.Delta;
		while ( _graphTimer >= GraphInterval )
		{
			_graphTimer -= GraphInterval;
			_graph1[_graphCursor % GraphSamples] = _plotValue1;
			_graph2[_graphCursor % GraphSamples] = _plotValue2;
			_graph3[_graphCursor % GraphSamples] = _plotValue3;
			_graphCursor++;
		}

		if ( _lastGraphUpdate < ScreenRefreshInterval )
			return;

		_lastGraphUpdate = 0;

		var count = Math.Min( _graphCursor, GraphSamples );
		for ( var i = 0; i < GraphSamples; i++ )
		{
			float r, g, b;
			if ( i < count )
			{
				var idx = (_graphCursor - 1 - i + GraphSamples) % GraphSamples;
				r = _graph1[idx];
				g = _graph2[idx];
				b = _graph3[idx];
			}
			else
			{
				r = 0.1f;
				g = 0.1f;
				b = 0.1f;
			}

			var offset = i * 4;
			_graphPixels[offset + 0] = (byte)(r * 255f);
			_graphPixels[offset + 1] = (byte)(g * 255f);
			_graphPixels[offset + 2] = (byte)(b * 255f);
			_graphPixels[offset + 3] = 255;
		}

		_graphTexture ??= Texture.Create( GraphSamples, 1 ).WithDynamicUsage().Finish();
		_graphTexture.Update( _graphPixels );

		var renderer = GameObject.GetComponentInChildren<SkinnedModelRenderer>();
		if ( !renderer.IsValid() ) return;

		var so = renderer.SceneObject;
		so.Attributes.Set( "GraphData", _graphTexture );

		so.Attributes.Set( "Grid", new Vector4( 16f, 16f, 0.1f, 1.0f ) );
		so.Attributes.Set( "GraphInfo", new Vector4( GraphSamples, 0f, 0f, 0f ) );
		so.Attributes.Set( "Ch1Color", ScreenColor( BeamColour ) );
		so.Attributes.Set( "Ch2Color", ScreenColor( Physgun.DefaultPullColor ) );
		so.Attributes.Set( "Ch3Color", new Vector4( 1f, 0f, 0f, 0.5f ) );
		so.Attributes.Set( "Band1", new Vector4( 0.5f, 0.3f, 0f, 0f ) );
		so.Attributes.Set( "Band2", new Vector4( 0.48f, 0.28f, 0f, 0f ) );
		so.Attributes.Set( "Band3", new Vector4( 0.52f, 0.32f, 0f, 0f ) );
	}
}
