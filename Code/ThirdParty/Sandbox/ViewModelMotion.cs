using System;

/// <summary>
/// How a first person weapon trails behind the player's steps, jumps and turns. From sandbox mode's Player.Camera.cs, fed with what the gmod server says instead of a controller.
/// </summary>
public sealed class ViewModelMotion
{
	private float _strideDistance;
	private readonly List<(double Time, Rotation Facing)> _lookHistory = new( 32 );

	public (float Vertical, float Lateral) GetBob( Vector3 velocity )
	{
		// Keep the stride on the player so switching weapons mid-step carries on from the same foot.
		const float strideLength = 288f;
		var speed = MathF.Min( velocity.WithZ( 0 ).Length, 320f );
		_strideDistance = (_strideDistance + speed * Time.Delta) % strideLength;

		// The weapon rises on each step and sways sideways once per pair of steps.
		var phase = MathF.Tau * (_strideDistance / strideLength);
		var amplitude = speed * 0.005f;
		var vertical = amplitude * (0.3f + 0.7f * MathF.Sin( phase * 2f ));
		var lateral = amplitude * (0.3f + 0.7f * MathF.Sin( phase ));
		return (vertical, lateral);
	}

	// Jump and landing response for the viewmodel, as two springs: how far the gun has dropped (positive = lower) and how far
	// the muzzle has tipped (degrees, positive = down). Taking off and landing both dip the gun and tip the muzzle down,
	// then it settles. In the air the gun trails the vertical speed.
	private float _drop;
	private float _dropVelocity;
	private float _tilt;
	private float _tiltVelocity;
	private float _tiltPush;
	private float _fallSpeed;
	private float _grounded = 1f;
	private bool _wasOnGround = true;
	private double _dropTime;

	/// <summary>
	/// How far the jump/land springs have pushed the viewmodel down (negative = up) and tipped its muzzle (degrees, positive = down),
	/// and how grounded the player is (0 in the air, 1 on the ground, eased) so the stride bob can fade out while airborne.
	/// </summary>
	public (float Drop, float Tilt, float Grounded) GetJumpLand( Vector3 velocity, bool isOnGround, bool allowFalling )
	{
		// Several view models can ask in one frame; only step the springs once.
		var now = Time.NowDouble;
		if ( now == _dropTime ) return (_drop, _tilt, _grounded);
		var delta = MathF.Min( (float)(now - _dropTime), 0.1f );
		_dropTime = now;

		// Only move modes that can fall count as airborne (same as the landing roll), so noclip, swimming and ladders
		// never record a fall speed or fade the stride bob.
		var onGround = isOnGround || !allowFalling;
		var verticalSpeed = allowFalling ? velocity.z : 0f;
		if ( !allowFalling ) _fallSpeed = 0f;

		if ( _wasOnGround && !onGround && verticalSpeed > 100f )
		{
			// Push off: the gun dips behind the body and the muzzle tips forward.
			_dropVelocity += 40f;
			_tiltPush = MathF.Max( _tiltPush, 20f );
		}
		else if ( !_wasOnGround && onGround )
		{
			// Touch down, sized by how fast we were falling: small for a hop, a thump for a big drop. The gun dips and the
			// muzzle tips down a beat later, then both settle.
			var impact = MathF.Min( _fallSpeed, 900f );
			_dropVelocity += impact * 0.22f;
			_tiltPush = MathF.Max( _tiltPush, impact * 0.045f );
			_fallSpeed = 0f;
		}

		// The muzzle is pushed towards a tip that fades quickly; following it through a spring delays the peak.
		_tiltPush *= MathF.Exp( -delta / 0.08f );

		if ( !onGround ) _fallSpeed = MathF.Max( 0f, -verticalSpeed );
		_wasOnGround = onGround;
		_grounded = _grounded.Approach( onGround ? 1f : 0f, delta / 0.15f );

		// In the air the gun trails the vertical speed: low while rising, floating up while falling.
		var dropTarget = onGround ? 0f : (verticalSpeed * 0.0015f).Clamp( -0.6f, 0.6f );

		// The tilt is slower than the dip, so the muzzle peaks after the drop, as it does in a hand-made landing.
		// Falling tips the muzzle back up a little, more the faster we drop, ready for the landing to tip it down.
		var tiltTarget = _tiltPush + (onGround ? 0f : (verticalSpeed * 0.02f).Clamp( -6f, 0f ));

		// Both slightly under-damped, so they overshoot once and settle. Stepped in slices of at most 1/60s: one
		// semi-implicit Euler step goes unstable above ~0.07s, which a low frame rate or a hitch frame would hit.
		var steps = Math.Max( 1, (int)MathF.Ceiling( delta * 60f ) );
		var dt = delta / steps;
		for ( var i = 0; i < steps; i++ )
		{
			_dropVelocity += (250f * (dropTarget - _drop) - 19f * _dropVelocity) * dt;
			_drop = (_drop + _dropVelocity * dt).Clamp( -4f, 4f );

			_tiltVelocity += (200f * (tiltTarget - _tilt) - 15f * _tiltVelocity) * dt;
			_tilt = (_tilt + _tiltVelocity * dt).Clamp( -15f, 15f );
		}

		return (_drop, _tilt, _grounded);
	}

	public Vector3 GetSway( Rotation facing )
	{
		var now = Time.NowDouble;
		var sampleTime = now - 0.1;
		var history = _lookHistory;

		if ( history.Count > 0 && now < history[^1].Time )
			history.Clear();

		if ( history.Count > 0 && now == history[^1].Time )
		{
			history[^1] = (now, facing);
		}
		else
		{
			history.Add( (now, facing) );
		}

		// Keep the frames either side of the sample time so the delay is the same at any frame rate.
		var first = 0;
		while ( first + 1 < history.Count && history[first + 1].Time <= sampleTime )
			first++;

		if ( first > 0 )
			history.RemoveRange( 0, first );

		var older = history[0];
		var pastFacing = older.Facing;
		if ( history.Count > 1 && sampleTime > older.Time )
		{
			var newer = history[1];
			var fraction = (float)((sampleTime - older.Time) / (newer.Time - older.Time));
			pastFacing = Rotation.Slerp( older.Facing, newer.Facing, fraction );
		}

		var turn = facing.Angles() - pastFacing.Angles();
		var offset = Vector3.Forward - turn.ToRotation().Forward;
		return facing * (offset * 1.5f);
	}
}
