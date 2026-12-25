using System;
using Vector = System.Numerics.Vector3;

// how scripts want a player's body to be, with the animation of the model itself that it plays, or null
public sealed record PlayerPose( bool IsSitting, bool IsOnFloor, bool IsSwimming, bool IsDucked, bool IsJumping, string Sequence );

// lets the gamemode choose how players stand, walk and sit
public static class PoseApi
{
	private const string FLOOR_SEAT = "sit_zen";

	// our bodies walk as fast as they move, which is the usual speed of an animation to scripts
	private const float LEAST_SPEED = 1;

	// asks scripts how a player's body should be now, returning null if they do not say
	public static PlayerPose Update( ClientLua lua, LuaEntity player, Vector velocity )
	{
		var moving = VectorApi.Make( lua.Api, velocity );
		var answer = lua.RunHooks( "CalcMainActivity", player, moving );
		lua.RunHook( "UpdateAnimation", player, VectorApi.Make( lua.Api, velocity ), Math.Max( velocity.Length(), LEAST_SPEED ) );

		if ( answer is null || !answer[1].IsNumber )
			return null;

		var translated = lua.RunHook( "TranslateActivity", player, answer[1] );
		var activity = SequenceApi.FindActivityName( lua, (int)(translated.IsNumber ? translated : answer[1]).Number ) ?? "";
		var number = answer[2].IsNumber ? (int)answer[2].Number : -1;
		var sequence = SequenceApi.Get( lua, player, number );

		if ( sequence is not null )
		{
			SequenceApi.Set( lua, player, number );
			activity = sequence.Activity;
		}

		return new PlayerPose(
			activity.Contains( "SIT" ) || activity.Contains( "DRIVE" ),
			sequence?.Name == FLOOR_SEAT || activity.Contains( "SIT_GROUND" ),
			activity.Contains( "SWIM" ),
			activity.Contains( "CROUCH" ),
			activity.Contains( "JUMP" ),
			sequence is null || lua.Sequences.Has( number ) ? null : sequence.Name );
	}
}
