using System;

// moves the parts of a shipped creature, as servers do not send how gmod's own ones walk
public sealed class CreatureMotion
{
	private const float EASE = 8f;
	private const float STILL_SPEED = 1f;

	// how far a leg reaches in a step and how high it lifts, for its length
	private const float STEP = 0.3f;
	private const float LONGEST_STEP = 0.55f;
	private const float LIFT = 0.18f;
	private const float FULL_LIFT_SPEED = 30f;
	private const float SHORTEST_ROUND = 0.22f;
	private const float LONGEST_ROUND = 1.1f;
	private const float BOB = 0.02f;
	private const int BENDS = 5;

	private const float FLYING_SPEED = 60f;
	private const float FLAPS = 5f;
	private const float FLAP_ANGLE = 45f;

	private readonly CreatureBody creature;
	private readonly BonePose pose;
	private readonly float leg_length;

	// when each leg steps, from 0 to 1
	private readonly float[] turns;
	private readonly Dictionary<int, Transform> placed = new();
	private Vector3 velocity;
	private float round;
	private float flight;

	// false once it stands like the model at rest
	public bool IsMoving => velocity.Length > STILL_SPEED || flight > 0.01f;

	public CreatureMotion( CreatureBody creature, SkinnedModelRenderer renderer )
	{
		this.creature = creature;
		renderer.UseAnimGraph = false;
		pose = new BonePose( renderer );
		leg_length = creature.Legs.Select( leg => creature.Parts[leg[0]].Joint.z - creature.Parts[leg[^1]].Tip.z ).DefaultIfEmpty().Max();
		turns = GetTurns();
	}

	// poses the creature for how fast it goes, as seen from itself
	public void Update( Vector3 wanted, float elapsed )
	{
		velocity = Vector3.Lerp( velocity, wanted, MathF.Min( 1, elapsed * EASE ) );
		flight = MathX.Lerp( flight, creature.Gait == CreatureBody.FLIES && wanted.Length > FLYING_SPEED ? 1 : 0, MathF.Min( 1, elapsed * EASE ) );
		placed.Clear();
		var sway = Vector3.Zero;

		if ( creature.Legs.Count > 0 )
		{
			var pace = velocity.WithZ( 0 );
			var time = (4 * STEP * leg_length / MathF.Max( pace.Length, STILL_SPEED )).Clamp( SHORTEST_ROUND, LONGEST_ROUND );
			round = (round + elapsed / time) % 1;
			var step = (pace * time / 4).ClampLength( leg_length * LONGEST_STEP );
			var effort = MathF.Min( 1, pace.Length / FULL_LIFT_SPEED );
			sway = Vector3.Up * MathF.Sin( round * MathF.Tau * 2 ) * leg_length * BOB * effort;

			for ( var i = 0; i < creature.Legs.Count; i++ )
			{
				Bend( creature.Legs[i], sway, GetStep( (round + turns[i]) % 1, step, effort ) );
			}
		}

		if ( flight > 0.01f )
			Flap( elapsed );

		for ( var i = 0; i < creature.Parts.Count; i++ )
		{
			var part = creature.Parts[i];

			if ( placed.TryGetValue( i, out var place ) )
				pose.Places[i] = place;
			else
				pose.Places[i] = part.Parent < 0 ? new Transform( part.Joint + sway ) : pose.Places[part.Parent].ToWorld( new Transform( part.Joint - creature.Parts[part.Parent].Joint ) );
		}

		pose.Write();
	}

	// returns how far a foot is from where it rests: it stays on the ground for half of the round and is brought forward in the other
	private Vector3 GetStep( float turn, Vector3 step, float effort )
	{
		if ( turn < 0.5f )
			return step * (1 - turn * 4);

		var fraction = (turn - 0.5f) * 2;
		return -step * MathF.Cos( fraction * MathF.PI ) + Vector3.Up * MathF.Sin( fraction * MathF.PI ) * leg_length * LIFT * effort;
	}

	// turns the parts of a leg until its foot is somewhere else than at rest
	private void Bend( int[] leg, Vector3 sway, Vector3 step )
	{
		var points = leg.Select( part => creature.Parts[part].Joint + sway ).Append( creature.Parts[leg[^1]].Tip + sway ).ToArray();
		var rotations = leg.Select( _ => Rotation.Identity ).ToArray();
		var target = creature.Parts[leg[^1]].Tip + step;

		for ( var i = 0; i < BENDS * leg.Length; i++ )
		{
			var joint = i % leg.Length;
			var turn = Rotation.FromToRotation( (points[^1] - points[joint]).Normal, (target - points[joint]).Normal );

			for ( var further = joint; further < leg.Length; further++ )
			{
				rotations[further] = turn * rotations[further];
				points[further + 1] = points[joint] + turn * (points[further + 1] - points[joint]);
			}
		}

		for ( var i = 0; i < leg.Length; i++ )
		{
			placed[leg[i]] = new Transform( points[i], rotations[i] );
		}
	}

	// spreads what is at the creature's sides and beats it up and down
	private void Flap( float elapsed )
	{
		round = (round + elapsed * FLAPS) % 1;
		var angle = MathF.Sin( round * MathF.Tau ) * FLAP_ANGLE.DegreeToRadian();

		for ( var i = 0; i < creature.Parts.Count; i++ )
		{
			var part = creature.Parts[i];

			if ( part.Parent < 0 || MathF.Abs( part.Joint.y ) < 1 || MathF.Abs( creature.Parts[part.Parent].Joint.y ) >= 1 )
				continue;

			var spread = new Vector3( 0, MathF.Sign( part.Joint.y ) * MathF.Cos( angle ), MathF.Sin( angle ) );
			var turn = Rotation.FromToRotation( (part.Tip - part.Joint).Normal, spread );
			placed[i] = new Transform( part.Joint, Rotation.Slerp( Rotation.Identity, turn, flight ) );
		}
	}

	// lets legs next to and in front of each other step in turns
	private float[] GetTurns()
	{
		var legs = creature.Legs;

		if ( legs.Count % 2 == 1 )
			return Enumerable.Range( 0, legs.Count ).Select( i => (float)i / legs.Count ).ToArray();

		var hips = legs.Select( leg => creature.Parts[leg[0]].Joint ).ToList();
		return hips.Select( hip => (hips.Count( other => other.y * hip.y > 0 && other.x > hip.x ) + (hip.y > 0 ? 1 : 0)) % 2 / 2f ).ToArray();
	}
}
