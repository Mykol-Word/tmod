using System;
using Sandbox.Animation;

// moves the hands, head and body of one of s&box's people through a gesture
public sealed class CharacterGesture
{
	private const string DUCK = "duck";

	// how much lower the shoulders are when crouched
	private const float CROUCH = 20;

	// how long one that is held goes on after it was last asked for
	private const float PATIENCE = 0.15f;

	private static readonly Dictionary<string, string> HANDS = new() { ["left"] = "hand_L", ["right"] = "hand_R" };

	private readonly SkinnedModelRenderer renderer;
	private readonly Dictionary<string, (Transform Start, Transform Home)> hands = new();
	private Gesture shown;
	private float time;
	private RealTimeSince asked;

	public CharacterGesture( SkinnedModelRenderer renderer )
	{
		this.renderer = renderer;
	}

	// starts a gesture, or goes on with one that is held
	public void Play( Gesture gesture )
	{
		asked = 0;

		if ( gesture == shown && gesture.Holds )
			return;

		// a hand that is in another gesture already still goes back to where it was before
		foreach ( var (part, bone) in HANDS )
		{
			if ( renderer.TryGetBoneTransform( bone, out var place ) )
			{
				var start = renderer.WorldTransform.ToLocal( place );
				hands[part] = (start, shown is not null && hands.TryGetValue( part, out var before ) ? before.Home : start);
			}
		}

		shown = gesture;
		time = 0;
	}

	// ends the gesture at once
	public void Stop()
	{
		if ( shown is not null )
			time = shown.Seconds;
	}

	// moves on and poses everything that moves like the person, on top of how far they look up and how low they crouch
	public void Update( IEnumerable<SkinnedModelRenderer> movers, float pitch, float duck )
	{
		if ( shown is null )
			return;

		time += Time.Delta;

		if ( shown.Holds && asked < PATIENCE )
			time = MathF.Min( time, shown.Tracks[0].Keys[^1].Time );

		var is_over = time >= shown.Seconds;

		foreach ( var mover in movers )
		{
			foreach ( var track in shown.Tracks )
			{
				if ( HANDS.ContainsKey( track.Part ) )
					MoveHand( mover.Animation.Parameters, track, is_over, duck );
				else
					mover.Animation.Parameters.TrySet( track.Part == DUCK ? DUCK : $"aim_{track.Part}", (is_over ? 0 : GetValue( track )) + (track.Part == DUCK ? duck : track.Part.EndsWith( "pitch" ) ? pitch : 0) );
			}
		}

		if ( is_over )
			shown = null;
	}

	private float GetValue( GestureTrack track )
	{
		var (from, to, share, weight) = shown.Find( track, time );
		return MathX.Lerp( track.Keys[from].Values[0], track.Keys[to].Values[0], share ) * weight;
	}

	private void MoveHand( GraphParameters parameters, GestureTrack track, bool is_over, float duck )
	{
		parameters.TrySet( $"ik.hand_{track.Part}.enabled", !is_over );

		if ( is_over || !hands.TryGetValue( track.Part, out var hand ) )
			return;

		var (from, to, share, weight) = shown.Find( track, time );
		var place = global::Transform.Lerp( GetPlace( track, from ), GetPlace( track, to ), share, true ).Add( Vector3.Down * CROUCH * duck, true );
		parameters.TrySet( $"ik.hand_{track.Part}", global::Transform.Lerp( time < shown.Seconds / 2 ? hand.Start : hand.Home, place, weight, true ) );
	}

	// returns where a key has a hand and how it is turned, as the back of the right hand and the palm of the left are its up
	private static Transform GetPlace( GestureTrack track, int key )
	{
		var (_, values, facing) = track.Keys[key];
		var palm = GetDirection( facing[1] );
		return new Transform( new Vector3( values[0], values[1], values[2] ), Rotation.LookAt( GetDirection( facing[0] ), track.Part == "left" ? palm : -palm ) );
	}

	private static Vector3 GetDirection( char letter )
	{
		return letter switch
		{
			'f' => Vector3.Forward,
			'b' => Vector3.Backward,
			'l' => Vector3.Left,
			'r' => Vector3.Right,
			'u' => Vector3.Up,
			_ => Vector3.Down
		};
	}
}
