using System;

/// <summary>
/// Shows the tool in use on the tool gun's screen.
/// </summary>
public sealed class Toolgun : ScreenWeapon
{
	const string SuccessImpactEffect = "weapons/toolgun/effects/impact-success.prefab";
	const string SuccessBeamEffect = "weapons/toolgun/effects/beam-success.prefab";

	/// <summary>
	/// The name of the tool in use.
	/// </summary>
	public string ToolName { get; set; } = "";

	/// <summary>
	/// Colour of the tool name and swipe edge on the viewmodel screen, independent of the HUD tint.
	/// Goes past 1 for HDR glow.
	/// </summary>
	static readonly Color ScreenColor = HudStyle.Brightened( HudLayer.DefaultTint, 2f );

	/// <summary>
	/// The mode the screen is switching to, and the one it showed before
	/// </summary>
	string _screenTarget;
	string _screenPrevious;

	const float SwipeJitter = 60f;
	const float SwipeEdgeWidth = 6f;

	/// <summary>
	/// Draws the current tool mode on the viewmodel screen. A new mode swipes in from the left over the old one,
	/// along a glowing, ragged edge that jumps about as it goes.
	/// </summary>
	protected override void DrawScreenContent( Rect rect, Painter paint )
	{
		var currentMode = ToolName;
		if ( currentMode != _screenTarget )
		{
			_screenPrevious = _screenTarget;
			_screenTarget = currentMode;
			StartScreenTransition();
		}

		if ( !InScreenTransition )
		{
			DrawScreen( _screenTarget, rect, paint );
			return;
		}

		// the edge runs from just off the left to just off the right, each row of dots offset at random
		var tick = (int)(Time.Now * 30f);
		var edgeBase = rect.Left - SwipeJitter + TransitionProgress * (rect.Width + SwipeJitter * 2);
		var rows = (int)rect.Height;
		const float rowHeight = 1f;
		var edgeColor = ScreenColor;

		for ( var row = 0; row < rows; row++ )
		{
			var top = rect.Top + row * rowHeight;

			// whole pixels, so the dots either side of the edge are fully lit and keep their HDR glow
			var edge = MathF.Round( edgeBase + (Hash( row, tick ) - 0.5f) * SwipeJitter );

			if ( _screenTarget is not null )
			{
				using var _ = paint.Scope();
				paint.Clip( new Rect( rect.Left, top, MathF.Max( edge - rect.Left, 0 ), rowHeight ) );
				DrawScreen( _screenTarget, rect, paint );
			}

			if ( _screenPrevious is not null )
			{
				using var _ = paint.Scope();
				paint.Clip( new Rect( edge, top, MathF.Max( rect.Right - edge, 0 ), rowHeight ) );
				DrawScreen( _screenPrevious, rect, paint );
			}

			paint.Fill = edgeColor;
			paint.Rect( new Rect( edge - SwipeEdgeWidth * 0.5f, top, SwipeEdgeWidth, rowHeight ) );
		}
	}

	/// <summary>Play the shared tool beam (including its sound) and impact.</summary>
	public void PlayToolEffects( Transform muzzle, Transform target )
	{
		if ( GameObject.GetPrefab( SuccessImpactEffect ) is { } impactPrefab )
		{
			var wt = target;
			wt.Rotation = wt.Rotation * new Angles( 90, 0, 0 );

			var impact = impactPrefab.Clone( wt, null, false );
			impact.Enabled = true;
		}

		if ( GameObject.GetPrefab( SuccessBeamEffect ) is { } beamEffect )
		{
			var wt = target;

			var go = beamEffect.Clone( new Transform( muzzle.Position ), null, false );

			foreach ( var beam in go.GetComponentsInChildren<BeamEffect>( true ) )
			{
				beam.TargetPosition = wt.Position;
			}

			go.Enabled = true;
		}

		SpinCoil();
	}

	protected override void OnUpdate()
	{
		ApplyCoilSpin();
		UpdateViewmodelScreen();
	}

	/// <summary>
	/// Draws the tool's text on the viewmodel screen's dot matrix in <see cref="ScreenColor"/>.
	/// </summary>
	void DrawScreen( string text, Rect rect, Painter paint )
	{
		if ( string.IsNullOrEmpty( text ) ) return;

		using var state = paint.Scope();

		// these settings are set for the HUD's font, you need to adjust these values if you are changing it
		const float nameSize = 16f;
		const float capHeight = 7f;
		const float capTop = 4.375f;

		paint.TextStyle = new TextStyle( HudStyle.Font, nameSize, ScreenColor ) { Alignment = TextFlag.LeftTop | TextFlag.SingleLine };
		var textSize = paint.MeasureText( text );

		var top = rect.Top + MathF.Floor( (rect.Height - capHeight) * 0.5f ) - capTop;

		paint.Translate( 0, top - MathF.Floor( top ) );
		top = MathF.Floor( top );

		const float scrollSpeed = 10f;
		var cycle = MathF.Ceiling( textSize.x + rect.Width * 0.5f );
		var x = MathF.Round( rect.Right - (Time.Now * scrollSpeed) % cycle );

		for ( ; x > rect.Left - textSize.x; x -= cycle )
			paint.Text( text, new Rect( x, top, textSize.x, textSize.y ) );
	}

	/// <summary>
	/// Cheap repeatable 0-1 noise for the swipe edge
	/// </summary>
	static float Hash( int a, int b )
	{
		var h = (uint)(a * 374761393 + b * 668265263);
		h = (h ^ (h >> 13)) * 1274126177;
		return (h & 0xffff) / 65535f;
	}
}
