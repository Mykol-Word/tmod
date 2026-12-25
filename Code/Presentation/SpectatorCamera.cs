using System;

// where someone who is dead or watching looks from, the way gmod decides it
public static class SpectatorCamera
{
	private const int DEATH_CAMERA = 1;
	private const int THROUGH_EYES = 4;
	private const int CHASE = 5;
	private const float DISTANCE = 96f;
	private const float DEAD_HEIGHT = 14f;
	private const float WALL_DISTANCE = 6f;

	// returns where the player sees the world from, given where they would if they were alive
	public static (Vector3 Position, Rotation Rotation) Get( WorldView world, Vector3 eyes, Rotation rotation )
	{
		var player = world.Client.Player;
		var mode = player.GetInt( "m_iObserverMode" );
		var is_dead = player.GetInt( "m_lifeState" ) != 0;
		var target = world.Find( player.GetInt( "m_hObserverTarget" ) );

		if ( FindCamera( world ) is { } camera )
			return camera.IsPlayer ? (GetEyes( world, camera ), camera.WorldRotation) : (camera.WorldPosition, camera.WorldRotation);

		if ( mode == THROUGH_EYES && target is not null )
			return (GetEyes( world, target ), target.IsPlayer ? Rotation.From( target.Entity.GetFloat( "m_angEyeAngles[0]" ), target.Entity.GetFloat( "m_angEyeAngles[1]" ), 0 ) : target.WorldRotation);

		if ( mode == CHASE && target is not null )
			return (StepBack( world, GetEyes( world, target ), rotation ), rotation);

		// the dead look at their own body
		if ( is_dead && mode <= DEATH_CAMERA )
			return (StepBack( world, world.Find( player.GetInt( "m_hRagdoll" ) )?.Corpse is { } corpse ? corpse.WorldPosition + Vector3.Up * DEAD_HEIGHT : eyes, rotation ), rotation);

		return (eyes, rotation);
	}

	// returns what the server has the player see from instead of their own eyes, or null
	public static EntityView FindCamera( WorldView world )
	{
		return world.Client.Player is { } player && world.Find( player.GetInt( "m_hViewEntity" ) ) is { IsLocal: false } view ? view : null;
	}

	// returns whose eyes the player sees through instead of their own, or null
	public static EntityView FindEyes( WorldView world )
	{
		return world.Client.Player is { } player && player.GetInt( "m_iObserverMode" ) == THROUGH_EYES ? world.Find( player.GetInt( "m_hObserverTarget" ) ) : null;
	}

	// returns what to look at of something that is watched
	private static Vector3 GetEyes( WorldView world, EntityView target )
	{
		if ( !target.IsPlayer )
			return target.GetTransform( world.ShownTime ).PointToWorld( target.Bounds.Center );

		if ( target.Entity.GetInt( "m_lifeState" ) != 0 && world.Find( target.Entity.GetInt( "m_hRagdoll" ) )?.Corpse is { } corpse )
			return corpse.WorldPosition + Vector3.Up * DEAD_HEIGHT;

		return world.Lua.GetEyes( world.Lua.Entities.Find( target.Entity ) ).Position;
	}

	// returns a point behind another, in front of any wall between them
	private static Vector3 StepBack( WorldView world, Vector3 from, Rotation rotation )
	{
		var end = from - rotation.Forward * DISTANCE;
		var trace = new MoveTrace( end );
		world.Map.Collision.Clip( ref trace, from, end, Vector3.One * WALL_DISTANCE, BspCollision.SOLID );
		return trace.IsStuck ? from : Vector3.Lerp( from, end, trace.Fraction );
	}
}
