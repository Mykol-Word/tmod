// takes an object away after some time, shrinking it at the end
public sealed class Fading : Component
{
	private const float SHRINKING = 0.5f;

	private TimeSince age;
	private Vector3 size;

	public float Seconds { get; set; }

	protected override void OnStart()
	{
		age = 0;
		size = LocalScale;
	}

	protected override void OnUpdate()
	{
		if ( age > Seconds + SHRINKING )
			DestroyGameObject();
		else if ( age > Seconds )
			LocalScale = size * (1 - (age - Seconds) / SHRINKING).Clamp( 0.01f, 1 );
	}
}
