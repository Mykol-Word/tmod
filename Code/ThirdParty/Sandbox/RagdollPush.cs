/// <summary>
/// How hard a ragdoll is thrown when a player or NPC dies, based on what killed them.
/// </summary>
public static class RagdollPush
{
	public static void ApplyBullet( ModelPhysics physics, Vector3 impulse, int hitBone )
	{
		if ( !physics.IsValid() || impulse == Vector3.Zero ) return;
		var bodies = physics.Bodies;
		if ( bodies.Count == 0 || physics.Model is null ) return;
		// A hitbox bone may have no rigidbody. Walk up to its nearest physics ancestor.
		var bones = physics.Model.Bones.AllBones;
		Rigidbody struck = null;
		for ( int bone = hitBone; bone >= 0 && bone < bones.Count; bone = bones[bone].Parent?.Index ?? -1 )
		{
			struck = bodies.FirstOrDefault( part => part.Bone == bone ).Component;
			if ( struck.IsValid() ) break;
		}

		// A trace against the NPC hull has no studio hitbox. Source defaults its force bone to zero.
		if ( !struck.IsValid() ) struck = bodies.FirstOrDefault().Component;
		if ( !struck.IsValid() ) return;

		// Source gives the struck body the full impulse, then shares a mass-weighted push with the other bodies.
		struck.ApplyImpulse( impulse );
		var point = struck.WorldPosition;
		if ( point == Vector3.Zero ) return;

		var mass = System.MathF.Max( 1, physics.Mass );
		foreach ( var part in bodies )
		{
			var body = part.Component;
			if ( body.IsValid() && body != struck )
				body.ApplyImpulseAt( point, impulse * (body.Mass / mass) );
		}
	}
}
