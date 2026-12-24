using System;

/// <summary>
/// Displays fading HUD indicators pointing toward recent damage sources.
/// </summary>
public sealed class PlayerDamageIndicators : Component
{
	const string Icon = "ui/damage_radial.png";

	float RadialDistanceFromCenter => 128f;
	float RadialIndicatorLifetime => 3f;
	float MinIndicatorDistance => 16f;

	List<(Vector3 WorldPos, TimeSince Lifetime)> radialIndicators = new();

	protected override void OnEnabled() => ServerSession.OnDamage += OnDamage;

	protected override void OnDisabled() => ServerSession.OnDamage -= OnDamage;

	protected override void OnPreRender()
	{
		if ( Scene.Camera is null ) return;

		UpdateRadialIndicators();
	}

	/// <summary>
	/// Draws each active damage indicator and removes indicators whose lifetime has elapsed.
	/// </summary>
	void UpdateRadialIndicators()
	{
		if ( radialIndicators.Count == 0 )
			return;

		using var painter = Scene.Camera.BeginHud();
		var playerPos = Scene.Camera.WorldPosition;
		var playerRot = Scene.Camera.WorldRotation;
		var center = Screen.Size / 2f;

		for ( int i = radialIndicators.Count - 1; i >= 0; i-- )
		{
			var entry = radialIndicators[i];
			if ( entry.Lifetime >= RadialIndicatorLifetime )
			{
				radialIndicators.RemoveAt( i );
				continue;
			}

			var dir = (entry.WorldPos - playerPos).WithZ( 0 ).Normal;
			var angle = -MathF.Atan2( dir.y, dir.x ) + playerRot.Angles().yaw.DegreeToRadian() - (MathF.PI / 2f);

			using var indicatorScope = painter.Scope();
			painter.Translate( center );
			painter.Rotate( angle.RadianToDegree() );

			var size = new Vector2( 256, 512 ) * Hud.Scale;
			var rect = new Rect( new Vector2( RadialDistanceFromCenter * Hud.Scale, -size.y / 2 ), size );

			// scale alpha based on damage dealt or something?
			float a = ( 1f - Curve.EaseOut.Evaluate( entry.Lifetime / RadialIndicatorLifetime) ).Clamp( 0, 0.8f );
			painter.Texture( Texture.Load( Icon ), rect, Color.Red.WithAlpha( a ) );
		}
	}

	void OnDamage( Vector3 origin )
	{
		// a blast at our feet has no direction worth showing
		var offset = (origin - Scene.Camera.WorldPosition).WithZ( 0 );
		if ( offset.Length < MinIndicatorDistance ) return;

		radialIndicators.Add( (origin, 0f) );
	}
}
