using System;
using Vector = System.Numerics.Vector3;

// directions and rotations as the source engine calculates them, with angles as pitch, yaw and roll in degrees
public static class SourceMath
{
	private const float SMALL = 0.001f;

	public static float ToRadians( float degrees )
	{
		return degrees * (MathF.PI / 180);
	}

	public static float ToDegrees( float radians )
	{
		return radians * (180 / MathF.PI);
	}

	// returns about how far the middle of a rope hangs below its ends
	public static float GetSag( float length, float distance )
	{
		return MathF.Sqrt( MathF.Max( 0, length - distance ) * distance * 3f / 8f );
	}

	// returns the directions that angles make forward, left and up
	public static (Vector Forward, Vector Left, Vector Up) GetAxes( Vector angles )
	{
		var (sin_pitch, cos_pitch) = MathF.SinCos( ToRadians( angles.X ) );
		var (sin_yaw, cos_yaw) = MathF.SinCos( ToRadians( angles.Y ) );
		var (sin_roll, cos_roll) = MathF.SinCos( ToRadians( angles.Z ) );

		return (
			new Vector( cos_pitch * cos_yaw, cos_pitch * sin_yaw, -sin_pitch ),
			new Vector( sin_roll * sin_pitch * cos_yaw - cos_roll * sin_yaw, sin_roll * sin_pitch * sin_yaw + cos_roll * cos_yaw, sin_roll * cos_pitch ),
			new Vector( cos_roll * sin_pitch * cos_yaw + sin_roll * sin_yaw, cos_roll * sin_pitch * sin_yaw - sin_roll * cos_yaw, cos_roll * cos_pitch ) );
	}

	// returns the angles of three directions at right angles to each other
	public static Vector GetAngles( Vector forward, Vector left, Vector up )
	{
		var flat = MathF.Sqrt( forward.X * forward.X + forward.Y * forward.Y );
		var pitch = ToDegrees( MathF.Atan2( -forward.Z, flat ) );

		if ( flat > SMALL )
			return new Vector( pitch, ToDegrees( MathF.Atan2( forward.Y, forward.X ) ), ToDegrees( MathF.Atan2( left.Z, up.Z ) ) );

		// looking straight up or down leaves only two of the three
		return new Vector( pitch, ToDegrees( MathF.Atan2( -left.X, left.Y ) ), 0 );
	}

	// returns the angles that look along a direction, from 0 to 360 degrees
	public static Vector GetAngles( Vector forward )
	{
		if ( forward.X == 0 && forward.Y == 0 )
			return new Vector( forward.Z > 0 ? 270 : 90, 0, 0 );

		var yaw = ToDegrees( MathF.Atan2( forward.Y, forward.X ) );
		var pitch = ToDegrees( MathF.Atan2( -forward.Z, MathF.Sqrt( forward.X * forward.X + forward.Y * forward.Y ) ) );
		return new Vector( pitch < 0 ? pitch + 360 : pitch, yaw < 0 ? yaw + 360 : yaw, 0 );
	}

	// returns the angles that look along a direction with their top towards another
	public static Vector GetAngles( Vector forward, Vector up )
	{
		var left = Normalize( Vector.Cross( up, forward ) );
		var length = forward.Length();
		var direction = length > 0 ? forward / length : forward;
		return GetAngles( direction, left, Vector.Cross( direction, left ) );
	}

	// returns a direction turned by angles
	public static Vector Rotate( Vector point, Vector angles )
	{
		var (forward, left, up) = GetAxes( angles );
		return forward * point.X + left * point.Y + up * point.Z;
	}

	// returns the angles of one rotation inside another
	public static Vector Combine( Vector outer, Vector inner )
	{
		var (forward, left, up) = GetAxes( inner );
		return GetAngles( Rotate( forward, outer ), Rotate( left, outer ), Rotate( up, outer ) );
	}

	// returns a direction as angles would have it
	public static Vector Unrotate( Vector point, Vector angles )
	{
		var (forward, left, up) = GetAxes( angles );
		return new Vector( Vector.Dot( point, forward ), Vector.Dot( point, left ), Vector.Dot( point, up ) );
	}

	// returns the angles of a rotation as another would have them
	public static Vector Separate( Vector outer, Vector inner )
	{
		var (forward, left, up) = GetAxes( inner );
		return GetAngles( Unrotate( forward, outer ), Unrotate( left, outer ), Unrotate( up, outer ) );
	}

	// returns angles turned around a direction, which goes further if it is longer than one as in gmod
	public static Vector RotateAroundAxis( Vector angles, Vector axis, float degrees )
	{
		var (sin, cos) = MathF.SinCos( ToRadians( degrees ) / 2 );
		var turn = axis * sin;
		var (forward, left, up) = GetAxes( angles );

		Vector Turn( Vector point )
		{
			return point + Vector.Cross( turn, point ) * (2 * cos) + Vector.Cross( turn, Vector.Cross( turn, point ) ) * 2;
		}

		return GetAngles( Turn( forward ), Turn( left ), Turn( up ) );
	}

	// returns angles part of the way from one to another, along the shortest turn but not at an even speed
	public static Vector Mix( Vector from, Vector to, float amount )
	{
		var turn = System.Numerics.Quaternion.Lerp( ToQuaternion( from ), ToQuaternion( to ), amount );
		return GetAngles( Vector.Transform( Vector.UnitX, turn ), Vector.Transform( Vector.UnitY, turn ), Vector.Transform( Vector.UnitZ, turn ) );
	}

	private static System.Numerics.Quaternion ToQuaternion( Vector angles )
	{
		var pitch = System.Numerics.Quaternion.CreateFromAxisAngle( Vector.UnitY, ToRadians( angles.X ) );
		var yaw = System.Numerics.Quaternion.CreateFromAxisAngle( Vector.UnitZ, ToRadians( angles.Y ) );
		var roll = System.Numerics.Quaternion.CreateFromAxisAngle( Vector.UnitX, ToRadians( angles.Z ) );
		return yaw * pitch * roll;
	}

	// returns an angle from -180 to 180 degrees
	public static float Normalize( float angle )
	{
		var turned = angle % 360;
		return turned > 180 ? turned - 360 : turned < -180 ? turned + 360 : turned;
	}

	// returns a direction with a length of one, or nothing if it had none
	public static Vector Normalize( Vector vector )
	{
		var length = vector.Length();
		return length > 0 ? vector / length : Vector.Zero;
	}
}
