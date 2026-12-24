// flies the camera around with the player's movement keys and mouse
public sealed class SpectatorCamera : Component
{
	[Property, Group( "Movement" )] public float Speed { get; set; } = 600f;
	[Property, Group( "Movement" )] public float RunMultiplier { get; set; } = 4f;

	protected override void OnUpdate()
	{
		var angles = WorldRotation.Angles() + Input.AnalogLook;
		angles.pitch = angles.pitch.Clamp( -89f, 89f );
		angles.roll = 0;
		WorldRotation = angles;

		var speed = Input.Down( "Run" ) ? Speed * RunMultiplier : Speed;
		WorldPosition += WorldRotation * Input.AnalogMove * speed * Time.Delta;
	}
}
