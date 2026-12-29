using System;
using Sandbox.Utility;

/// <summary>
/// The beam between a physgun and what it points at or holds.
/// </summary>
public sealed class Physgun : Component
{
	const string BeamPrefab = "weapons/physgun/beam.prefab";
	const string EndPointEffectPrefab = "weapons/physgun/effects/beam-end.prefab";
	const string GrabEffectPrefab = "weapons/physgun/effects/grab.prefab";

	const float EarDistance = 32f;

	LineRenderer BeamRenderer;

	/// <summary>
	/// Spring frequency of the beam's middle point. Higher values follow the physgun aim more tightly.
	/// </summary>
	[Property, Group( "Beam" )] public float BeamFrequency { get; set; } = 128.0f;

	/// <summary>
	/// Damping ratio of the beam's middle point. Below 1 overshoots, lower values wobble.
	/// </summary>
	[Property, Group( "Beam" ), Range( 0, 1 )] public float BeamDamping { get; set; } = 0.8f;

	/// <summary>
	/// How far, in degrees, the beam's middle point may swing away from the aim direction when the camera moves fast.
	/// </summary>
	[Property, Group( "Beam" ), Range( 0, 45 )] public float BeamMaxSway { get; set; } = 5.0f;

	/// <summary>
	/// How thin and how thick the beam gets, in units.
	/// </summary>
	[Property, Group( "Beam" )] public Vector2 BeamWidth { get; set; } = new( 0.4f, 1.1f );

	/// <summary>
	/// Leaves out the sounds of the beam and of what it grabs.
	/// </summary>
	[Property] public bool IsSilent { get; set; }

	Vector3.SpringDamped middleSpring = new Vector3.SpringDamped( 0, 0 );

	float _prevBeamDistance;
	GameObject _endPointEffect;
	GameObject _grabEffect;

	/// <summary>
	/// The physgun's colours when the holder hasn't picked any
	/// </summary>
	public static Color DefaultBeamColor => new( 0.48f, 0.88f, 1f );
	public static Color DefaultPullColor => new( 1f, 0.549f, 0f );

	/// <summary>
	/// A part of the physgun in exactly <paramref name="color"/>. The colour the part has in its prefab only says how bright
	/// it glows: it stays that bright to the eye in <paramref name="reference"/>, the default, and brighter or darker colours
	/// scale every part alike.
	/// </summary>
	public static Color Tint( Color original, Color color, Color reference )
	{
		return (color * (Luminance( original ) / Luminance( reference ))).WithAlpha( original.a );
	}

	/// <summary>
	/// <see cref="Tint(Color, Color, Color)"/> for a part in the beam colour
	/// </summary>
	public static Color Tint( Color original, Color color ) => Tint( original, color, DefaultBeamColor );

	/// <summary>
	/// The colour a gmod player chose for their physgun, whose glow may count for more than white.
	/// </summary>
	public static Color FindColour( Entity player )
	{
		var chosen = player.GetVector( "m_WeaponColor" );
		return new Color( chosen.X, chosen.Y, chosen.Z ) * (1 / MathF.Max( 1, MathF.Max( chosen.X, MathF.Max( chosen.Y, chosen.Z ) ) ));
	}

	public static float Luminance( Color color ) => 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;

	protected override void OnStart()
	{
		BeamRenderer = GameObject.Clone( BeamPrefab, new CloneConfig { Parent = GameObject, StartEnabled = false } ).GetComponent<LineRenderer>( true );
		Silence( BeamRenderer.GameObject );
		BeamRenderer.Width = BeamRenderer.Width with { ValueRange = BeamWidth };
	}

	protected override void OnDestroy() => HideBeam();

	void Silence( GameObject effect )
	{
		if ( !IsSilent ) return;

		foreach ( var sound in effect.GetComponentsInChildren<SoundPointComponent>( true ) )
			sound.Enabled = false;
	}

	/// <summary>
	/// Shows the beam from the muzzle to a point, which may be on an object it holds.
	/// </summary>
	public void UpdateBeam( Transform source, Vector3 aimForward, Vector3 end, Vector3 endNormal, bool grabbed, Color color )
	{
		if ( !BeamRenderer.IsValid() ) return;

		var endTx = new Transform( end, Rotation.LookAt( endNormal ) );

		if ( grabbed )
		{
			if ( _endPointEffect != null )
			{
				ITemporaryEffect.DisableLoopingEffects( _endPointEffect );
				_endPointEffect = null;
			}

			if ( !_grabEffect.IsValid() )
			{
				_grabEffect = GameObject.Clone( GrabEffectPrefab, endTx );
				if ( _grabEffect.IsValid() && _grabEffect.GetComponent<PhysgunGrabSpark>()?.Spark is { } spark )
				{
					var sparks = GameObject.Clone( spark, new CloneConfig { Transform = endTx, StartEnabled = false } );
					Silence( sparks );
					sparks.Enabled = true;
				}
			}

			if ( _grabEffect.IsValid() )
			{
				_grabEffect.WorldTransform = endTx;
			}

		}
		else
		{
			if ( _grabEffect != null )
			{
				_grabEffect.Destroy();
				_grabEffect = null;
			}

			if ( !_endPointEffect.IsValid() )
			{
				_endPointEffect = GameObject.Clone( EndPointEffectPrefab, endTx );
			}

			if ( _endPointEffect.IsValid() )
			{
				_endPointEffect.WorldTransform = endTx;
			}
		}

		// the beam's own sounds are at its object, which are the holder's
		BeamRenderer.WorldPosition = Scene.Camera.WorldPosition + aimForward * EarDistance;
		PhysgunEffectColor.Apply( BeamRenderer.GameObject, color );
		PhysgunEffectColor.Apply( grabbed ? _grabEffect : _endPointEffect, color );

		bool justEnabled = !BeamRenderer.GameObject.Enabled;

		if ( BeamRenderer.VectorPoints == null || BeamRenderer.VectorPoints.Count != 4 )
			BeamRenderer.VectorPoints = new List<Vector3>( [0, 0, 0, 0] );

		var distance = source.Position.Distance( end );
		var targetMiddle = source.Position + source.Forward * distance * 0.33f;
		targetMiddle = targetMiddle + Noise.FbmVector( 2, Time.Now * 400.0f, Time.Now * 100.0f ) * 1.0f;

		if ( !justEnabled )
		{
			// If the beam halved or more in a single frame, snap the spring to the new position to avoid shakiness
			if ( _prevBeamDistance > 1f && distance / _prevBeamDistance < 0.5f )
			{
				middleSpring = new Vector3.SpringDamped( targetMiddle, targetMiddle, BeamFrequency, BeamDamping );
			}

			// Ensure the middle point is never behind the first one
			var alongFwd = Vector3.Dot( middleSpring.Current - source.Position, source.Forward );
			if ( alongFwd < 0 )
			{
				var clamped = middleSpring.Current - source.Forward * alongFwd;
				middleSpring = new Vector3.SpringDamped( clamped, targetMiddle, BeamFrequency, BeamDamping );
			}
		}
		_prevBeamDistance = distance;

		middleSpring.Target = targetMiddle;
		middleSpring.Frequency = BeamFrequency;
		middleSpring.Damping = BeamDamping;
		middleSpring.Update( Time.Delta );

		var restMiddle = source.Position + aimForward * distance * 0.33f;
		var maxSway = distance * 0.33f * MathF.Tan( BeamMaxSway.DegreeToRadian() );
		var sway = middleSpring.Current - restMiddle;
		if ( sway.Length > maxSway )
		{
			middleSpring.Current = restMiddle + sway.Normal * maxSway;
		}

		BeamRenderer.VectorPoints[0] = source.Position;
		BeamRenderer.VectorPoints[1] = middleSpring.Current;

		var beamEnd = grabbed ? end : end + endNormal * 3;
		var endHook = grabbed ? end + endNormal * 10 : beamEnd;
		BeamRenderer.VectorPoints[2] = Vector3.Lerp( endHook, BeamRenderer.VectorPoints[1], 0.3f + MathF.Sin( Time.Now * 10.0f ) * 0.2f );
		BeamRenderer.VectorPoints[3] = beamEnd;

		if ( justEnabled )
		{
			BeamRenderer.GameObject.Enabled = true;
			_prevBeamDistance = distance;
			BeamRenderer.VectorPoints[1] = targetMiddle;
			middleSpring = new Vector3.SpringDamped( targetMiddle, targetMiddle, BeamFrequency, BeamDamping );
		}

	}

	/// <summary>
	/// Stops showing the beam.
	/// </summary>
	public void CloseBeam()
	{
		HideBeam();
	}

	/// <summary>
	/// Takes the beam and its end effects off screen, leaving the outline alone
	/// </summary>
	void HideBeam()
	{
		if ( !BeamRenderer.IsValid() ) return;

		BeamRenderer.GameObject.Enabled = false;

		if ( _endPointEffect.IsValid() )
		{
			ITemporaryEffect.DisableLoopingEffects( _endPointEffect );
			_endPointEffect = null;
		}

		if ( _grabEffect.IsValid() )
		{
			_grabEffect.Destroy();
			_grabEffect = null;
		}
	}
}

internal sealed class PhysgunGrabSpark : Component
{
	[Property] public PrefabFile Spark { get; set; }
}
