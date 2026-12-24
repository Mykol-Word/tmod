using System;

// remembers where an entity has been, to show it moving smoothly between snapshots
public sealed class EntityMotion
{
	private const int MAX_SAMPLES = 32;
	private const float TELEPORT_SPEED = 5000f;

	private readonly record struct Sample( double Time, Vector3 Position, Rotation Rotation );

	private readonly List<Sample> samples = new();

	public Vector3 Velocity { get; private set; }

	// forgets the past, so that the next place is jumped to
	public void Clear()
	{
		samples.Clear();
	}

	// adds where the entity is at a point in server time
	public void Add( double time, Vector3 position, Rotation rotation )
	{
		if ( samples.Count > 0 )
		{
			var last = samples[^1];
			var elapsed = (float)(time - last.Time);

			if ( elapsed <= 0 )
				return;

			Velocity = (position - last.Position) / elapsed;

			if ( Velocity.Length > TELEPORT_SPEED )
			{
				Velocity = Vector3.Zero;
				Clear();
			}
		}

		if ( samples.Count == MAX_SAMPLES )
			samples.RemoveAt( 0 );

		samples.Add( new Sample( time, position, rotation ) );
	}

	// returns where the entity was at a point in server time, or its closest known place
	public Transform Get( double time )
	{
		if ( samples.Count == 0 )
			return Transform.Zero;

		var next = samples.FindIndex( sample => sample.Time >= time );

		if ( next < 0 )
			return new Transform( samples[^1].Position, samples[^1].Rotation );

		if ( next == 0 )
			return new Transform( samples[0].Position, samples[0].Rotation );

		var from = samples[next - 1];
		var to = samples[next];
		var fraction = (float)((time - from.Time) / (to.Time - from.Time));
		return new Transform( Vector3.Lerp( from.Position, to.Position, fraction ), Rotation.Slerp( from.Rotation, to.Rotation, fraction ) );
	}
}
