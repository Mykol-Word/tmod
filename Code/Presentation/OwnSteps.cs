using System;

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
	private const int DUCKING_FLAG = 2;

	private readonly Random random = new();
	private TimeUntil next_step;
	private bool was_on_ground = true;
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

	// plays a step on whatever is under the camera
	private void Step( float volume )
	{
		next_step = GetInterval();
		var eyes = Scene.Camera.WorldPosition;
		var height = Player.Client.Player.GetVector( "m_ViewOffset" ).Z;
		var ground = Scene.Trace.Ray( eyes, eyes + Vector3.Down * (height + REACH) ).Run();
		Sounds.PlayOwn( GroundKind.For( ground.Surface ).GetStepSound( random ), volume );
	}

	// returns the seconds between steps the way the base gamemode does
	private float GetInterval()
	{
		var player = Player.Client.Player;
		var seconds = player.GetFloat( "m_flMaxspeed" ) switch
		{
			<= 100 => 0.4f,
			<= 300 => 0.35f,
			_ => 0.25f
		};

		return (player.GetInt( "m_fFlags" ) & DUCKING_FLAG) != 0 ? seconds + 0.05f : seconds;
	}
}
