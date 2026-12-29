using System;

// remembers where an entity has been, to show it moving smoothly between snapshots
public sealed class EntityMotion
{
	private const int MAX_SAMPLES = 32;
	private const float TELEPORT_SPEED = 5000f;

	private readonly record struct Sample( double Time, Vector3 Position, Rotation Rotation );

	private readonly List<Sample> samples = new();

	// where the entity was before the past was forgotten
	private Transform last_place = Transform.Zero;

	public Vector3 Velocity { get; private set; }

	// forgets the past, so that the next place is jumped to
	public void Clear()
	{
		if ( samples.Count > 0 )
			last_place = new Transform( samples[^1].Position, samples[^1].Rotation );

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

			if ( IsStill && last.Position == position && last.Rotation == rotation )
			{
				Extend( time );
				return;
			}

			Velocity = (position - last.Position) / elapsed;

			if ( Velocity.Length > TELEPORT_SPEED )
			{
				Velocity = Vector3.Zero;
				Clear();
			}
		}

		// the oldest go many at once, as the rest have to be moved
		if ( samples.Count == MAX_SAMPLES * 2 )
			samples.RemoveRange( 0, MAX_SAMPLES );

		samples.Add( new Sample( time, position, rotation ) );
	}

	// true while the entity was in the same place the last two times
	public bool IsStill => samples.Count > 1 && samples[^1].Position == samples[^2].Position && samples[^1].Rotation == samples[^2].Rotation;

	// notes that an entity that is still has not moved up to a point in server time
	public void Extend( double time )
	{
		if ( time > samples[^1].Time )
			samples[^1] = samples[^1] with { Time = time };
	}

	// returns true if the entity is where it was before a point in server time and has been since
	public bool IsAtRest( double time )
	{
		return IsStill && samples[^2].Time <= time;
	}

	// returns where the entity was at a point in server time, or its closest known place
	public Transform Get( double time )
	{
		if ( samples.Count == 0 )
			return last_place;

		if ( samples[^1].Time < time || IsAtRest( time ) )
			return new Transform( samples[^1].Position, samples[^1].Rotation );

		var next = samples.Count - 1;

		while ( next > 0 && samples[next - 1].Time >= time )
		{
			next--;
		}

		if ( next == 0 )
			return new Transform( samples[0].Position, samples[0].Rotation );

		var from = samples[next - 1];
		var to = samples[next];
		var fraction = (float)((time - from.Time) / (to.Time - from.Time));
		return new Transform( Vector3.Lerp( from.Position, to.Position, fraction ), Rotation.Slerp( from.Rotation, to.Rotation, fraction ) );
	}
}
