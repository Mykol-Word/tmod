using System;

// gives models the solid parts and joints they fall over with
public static class ModelBodies
{
	private const int MAX_BODIES = 64;
	private const float LEAST_TURN = 1f;
	private const float MOST_TURN = 179f;
	private const float MOST_MASS = 10000f;

	// what turns the axis that joints turn around, which is up, to be another
	private static readonly Rotation TO_X = Rotation.FromAxis( Vector3.Left, 90 );
	private static readonly Rotation TO_Y = Rotation.FromAxis( Vector3.Forward, -90 );

	// adds what a model's collision file says about its parts
	public static void Add( ModelBuilder builder, MdlFile file, PhyFile collision, MdlDetails details )
	{
		var count = Math.Min( collision.Solids.Count, details.Solids.Count );

		if ( count > MAX_BODIES || collision.Solids.Take( count ).Any( solid => solid.Hulls.Count == 0 ) )
			return;

		for ( var i = 0; i < count; i++ )
		{
			var part = details.Solids[i];
			var body = builder.AddBody( part.Mass.Clamp( 0, MOST_MASS ), Surface.FindByName( part.Surface ), file.Bones[part.Bone].Name );

			foreach ( var hull in collision.Solids[i].Hulls )
			{
				body.AddHull( hull.Corners.Select( corner => (Vector3)corner ).ToArray() );
			}
		}

		var joined = new HashSet<(int, int)>();

		foreach ( var joint in details.Joints )
		{
			if ( joint.Parent < 0 || joint.Parent >= count || joint.Child < 0 || joint.Child >= count || joint.Parent == joint.Child )
				continue;

			joined.Add( (Math.Min( joint.Parent, joint.Child ), Math.Max( joint.Parent, joint.Child )) );
			Join( builder, joint, FindRest( file, details.Solids[joint.Parent].Bone ).ToLocal( FindRest( file, details.Solids[joint.Child].Bone ) ) );
		}

		for ( var i = 0; i < count; i++ )
		{
			for ( var j = i + 1; j < count; j++ )
			{
				if ( details.Bumping?.Contains( (i, j) ) == false && !joined.Contains( (i, j) ) )
					builder.AddCollisionExclusion( i, j );
			}
		}
	}

	// joins two parts, given where the second rests from the first
	private static void Join( ModelBuilder builder, MdlJoint joint, Transform rest )
	{
		var turns = new[] { joint.Most.X - joint.Least.X, joint.Most.Y - joint.Least.Y, joint.Most.Z - joint.Least.Z };
		var free = Enumerable.Range( 0, turns.Length ).Where( axis => turns[axis] > LEAST_TURN ).ToList();

		if ( free.Count == 0 )
		{
			builder.AddFixedJoint( joint.Parent, joint.Child, rest, Transform.Zero );
			return;
		}

		if ( free.Count == 1 )
		{
			var (turn, least, most) = free[0] switch
			{
				0 => (TO_X, joint.Least.X, joint.Most.X),
				1 => (TO_Y, joint.Least.Y, joint.Most.Y),
				_ => (Rotation.Identity, joint.Least.Z, joint.Most.Z)
			};

			builder.AddHingeJoint( joint.Parent, joint.Child, rest.WithRotation( rest.Rotation * turn ), new Transform( Vector3.Zero, turn ) ).WithTwistLimit( Limit( least ), Limit( most ) );
			return;
		}

		// the engine swings parts in a cone, which points to the middle of where valve's may go
		var middle = Rotation.FromAxis( Vector3.Up, (joint.Least.Z + joint.Most.Z) / 2 ) * Rotation.FromAxis( Vector3.Left, (joint.Least.Y + joint.Most.Y) / 2 );
		builder.AddBallJoint( joint.Parent, joint.Child, rest.WithRotation( rest.Rotation * middle * TO_X ), new Transform( Vector3.Zero, TO_X ) )
			.WithSwingLimit( Limit( (turns[1] + turns[2]) / 4 ) )
			.WithTwistLimit( Limit( joint.Least.X ), Limit( joint.Most.X ) );
	}

	private static float Limit( float turn )
	{
		return turn.Clamp( -MOST_TURN, MOST_TURN );
	}

	// returns where a bone rests in the model
	private static Transform FindRest( MdlFile file, int index )
	{
		var bone = file.Bones[index];
		var rest = new Transform( bone.Position, bone.Rotation );
		return bone.Parent < 0 ? rest : FindRest( file, bone.Parent ).ToWorld( rest );
	}
}
