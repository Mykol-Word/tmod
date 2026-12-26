// makes the player's own footsteps, which gmod leaves to each client
public sealed class OwnSteps : Component
{
	private const float SLOWEST = 90f;
	private const float SLOWEST_DUCKED = 60f;
	private const float RUNNING = 220f;
	private const float WALK_VOLUME = 0.2f;
	private const float RUN_VOLUME = 0.5f;
	private const float HARD_LANDING = 175f;
	private const float REACH = 48f;
	private const float USUAL_WAIT = 0.35f;
	private const int DUCKING_FLAG = 2;

	private TimeUntil next_step;
	private bool was_on_ground = true;
	private bool is_right;
	private float fall_speed;

	public PlayerControl Player { get; set; }
	public SoundView Sounds { get; set; }

	protected override void OnUpdate()
	{
		if ( Player.Client.Player is not { } player || Player.Prediction is not { IsActive: true } prediction || player.GetInt( "movetype" ) != (int)MoveType.Walk )
			return;

		var is_ducked = (player.GetInt( "m_fFlags" ) & DUCKING_FLAG) != 0;
		var speed = prediction.Velocity.WithZ( 0 ).Length;

		if ( was_on_ground && !prediction.IsOnGround && prediction.Velocity.z > 0 )
			Step( 1 );
		else if ( !was_on_ground && prediction.IsOnGround && fall_speed > HARD_LANDING )
			Step( 1 );
		else if ( prediction.IsOnGround && next_step && speed >= (is_ducked ? SLOWEST_DUCKED : SLOWEST) )
			Step( speed < RUNNING ? WALK_VOLUME : RUN_VOLUME );

		was_on_ground = prediction.IsOnGround;
		fall_speed = -prediction.Velocity.z;
	}

	// plays a step on whatever is under the camera, unless scripts have one of their own
	private void Step( float volume )
	{
		var lua = Player.Lua.Lua;
		next_step = lua.RunHook( "PlayerStepSoundTime", lua.LocalPlayer, 0, Input.Down( "Walk" ) ).TryNumber( out var wait ) ? (float)wait / 1000 : USUAL_WAIT;
		is_right = !is_right;

		var eyes = Scene.Camera.WorldPosition;
		var height = Player.Client.Player.GetVector( "m_ViewOffset" ).Z;
		var ground = lua.World.Trace( new TraceQuery( eyes, eyes + Vector3.Down * (height + REACH), default, default, uint.MaxValue, false, entity => entity != Player.Client.Player ) );
		var sound = lua.Sounds.Pick( (lua.Surfaces.Find( ground.Surface ) ?? lua.Surfaces[0]).GetStep( is_right ) );
		var place = VectorApi.Make( lua.Api, Player.Prediction.Origin );

		if ( !lua.RunHook( "PlayerFootstep", lua.LocalPlayer, place, is_right ? 1 : 0, sound, volume, LuaValue.Nil ).IsTrue )
			Sounds.PlayOwn( sound, volume );
	}
}
