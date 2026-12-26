using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Quaternion = System.Numerics.Quaternion;
using Vector = System.Numerics.Vector3;

[TestClass]
public class MovementTests
{
	private const float TICK = 0.015f;
	private static readonly MoveSettings settings = new();

	[TestMethod]
	public void BoxGridFollowsWhatMoves()
	{
		var grid = new BoxGrid<string>();

		for ( var i = 0; i < 500; i++ )
		{
			grid.Move( "crate", new Vector( i * 100 ), new Vector( i * 100 + 10 ) );
		}

		Assert.AreEqual( 0, grid.Find( Vector.Zero, new Vector( 10 ) ).Count );
		CollectionAssert.AreEqual( new[] { "crate" }, grid.Find( new Vector( 49900 ), new Vector( 49910 ) ) );
		grid.Remove( "crate" );
		Assert.AreEqual( 0, grid.Find( new Vector( 49900 ), new Vector( 49910 ) ).Count );
	}

	[TestMethod]
	public void PathsOnlyCrossTheBoxesTheyPass()
	{
		var (low, high) = (new Vector( 100, -10, -10 ), new Vector( 120, 10, 10 ));
		Assert.IsTrue( ConvexShape.Crosses( Vector.Zero, new Vector( 200, 0, 0 ), Vector.Zero, low, high ) );
		Assert.IsFalse( ConvexShape.Crosses( Vector.Zero, new Vector( 50, 0, 0 ), Vector.Zero, low, high ) );
		Assert.IsFalse( ConvexShape.Crosses( Vector.Zero, new Vector( 200, 200, 0 ), Vector.Zero, low, high ) );
		Assert.IsTrue( ConvexShape.Crosses( Vector.Zero, new Vector( 200, 200, 0 ), new Vector( 100 ), low, high ) );
	}

	[TestMethod]
	public void LaddersAreClimbedToTheirEndsAndJumpedOff()
	{
		var movement = new PlayerMovement( ( _, end, _ ) => new MoveTrace( end ), _ => false );
		var start = new MoveState { Type = MoveType.Ladder, Ladder = new Ladder( new Vector( 0, 0, 100 ), Vector.Zero ), Origin = new Vector( 0, 0, 10 ) };
		var state = movement.Run( start, new UserCommand { Buttons = PlayerButtons.Forward, Forward = 200, Pitch = -60 }, settings, TICK );
		Assert.AreEqual( 13, state.Origin.Z, 0.01f );
		Assert.AreEqual( 7, movement.Run( start, new UserCommand { Buttons = PlayerButtons.Forward, Forward = 200, Pitch = 60 }, settings, TICK ).Origin.Z, 0.01f );
		Assert.AreEqual( 10, movement.Run( start, new UserCommand(), settings, TICK ).Origin.Z, 0.01f );

		for ( var i = 0; i < 100; i++ )
		{
			state = movement.Run( state, new UserCommand { Buttons = PlayerButtons.Forward, Forward = 200, Pitch = -60 }, settings, TICK );
		}

		Assert.AreEqual( 100, state.Origin.Z, 3 );
		state = movement.Run( state, new UserCommand { Buttons = PlayerButtons.Jump }, settings, TICK );
		Assert.AreEqual( MoveType.Walk, state.Type );
		Assert.IsTrue( state.Velocity.X > 190 );
	}

	[TestMethod]
	public void HooksChangeHowThePlayerMoves()
	{
		var hooks = new TestHooks();
		var movement = MakeWorld();
		movement.Hooks = hooks;
		var state = new MoveState { Type = MoveType.Walk, IsOnGround = true, Grip = 1, Origin = new Vector( 0, 0, 0.03125f ) };
		var command = new UserCommand { Forward = 10000 };

		// the server only lets the second limit be raised before moving, not while the move is set up
		hooks.OnSetup = move => (move.MaxSpeed, move.MaxClientSpeed) = (500, 500);
		Assert.AreEqual( settings.WalkSpeed, Settle().Velocity.X, 1 );
		hooks.OnSetup = move => move.MaxClientSpeed = 50;
		Assert.AreEqual( 50, Settle().Velocity.X, 1 );
		hooks.OnSetup = move => move.MoveAngles = new Vector( 0, 90, 0 );
		Assert.AreEqual( settings.WalkSpeed, Settle().Velocity.Y, 1 );
		hooks.OnSetup = null;

		hooks.OnMove = move =>
		{
			(move.MaxSpeed, move.MaxClientSpeed) = (300, 300);
			return false;
		};
		Assert.AreEqual( 300, Settle().Velocity.X, 1 );

		hooks.OnMove = move =>
		{
			move.Origin = new Vector( 5, 0, 0 );
			return true;
		};
		Assert.AreEqual( new Vector( 5, 0, 0 ), Settle().Origin );

		hooks.OnFinish = _ => true;
		Assert.AreEqual( state.Origin, Settle().Origin );

		MoveState Settle()
		{
			var result = state;

			for ( var i = 0; i < 100; i++ )
			{
				result = movement.Run( result, command, settings, TICK );
			}

			return result;
		}
	}

	private sealed class TestHooks : IMoveHooks
	{
		public Action<MoveData> OnSetup { get; set; }
		public Func<MoveData, bool> OnMove { get; set; }
		public Func<MoveData, bool> OnFinish { get; set; }

		public void Setup( MoveData move, UserCommand command )
		{
			OnSetup?.Invoke( move );
		}

		public bool Move( MoveData move )
		{
			return OnMove?.Invoke( move ) == true;
		}

		public bool Finish( MoveData move )
		{
			return OnFinish?.Invoke( move ) == true;
		}

		public void Jump( float speed )
		{
		}

		public void Land( float speed, bool is_in_water )
		{
		}
	}

	[TestMethod]
	public void BoxGridFindsWhatTouchesABoxOnce()
	{
		var random = new Random( 1 );
		var grid = new BoxGrid<int>();
		var boxes = new List<(Vector Low, Vector High)>();
		Vector Pick( float most ) => new( random.NextSingle() * most, random.NextSingle() * most, random.NextSingle() * most );

		for ( var i = 0; i < 500; i++ )
		{
			var low = Pick( 8000 ) - new Vector( 4000 );
			boxes.Add( (low, low + Pick( i % 50 == 0 ? 9000 : 300 )) );
			grid.Add( i, boxes[i].Low, boxes[i].High );
		}

		for ( var i = 0; i < 200; i++ )
		{
			var low = Pick( 8000 ) - new Vector( 4000 );
			var high = low + Pick( i % 4 == 0 ? 9000 : 400 );
			var expected = Enumerable.Range( 0, boxes.Count ).Where( n => Touch( boxes[n].Low, high ) && Touch( low, boxes[n].High ) ).ToList();
			CollectionAssert.AreEquivalent( expected, grid.Find( low, high ) );
		}

		Assert.AreEqual( 0, grid.Find( new Vector( float.NaN ), new Vector( float.NaN ) ).Count );
		static bool Touch( Vector low, Vector high ) => low.X <= high.X && low.Y <= high.Y && low.Z <= high.Z;
	}

	[TestMethod]
	public void WalkingReachesWalkSpeedAndStops()
	{
		var movement = MakeWorld();
		var state = Hold( movement, Start(), PlayerButtons.Forward, 100 );
		Assert.AreEqual( settings.WalkSpeed, state.Velocity.X, 0.01f );
		Assert.IsTrue( state.IsOnGround );
		Assert.AreEqual( 0, Hold( movement, state, default, 100 ).Velocity.Length() );
	}

	[TestMethod]
	public void SprintingAndDuckingChangeSpeed()
	{
		var movement = MakeWorld();
		Assert.AreEqual( settings.SprintSpeed, Hold( movement, Start(), PlayerButtons.Forward | PlayerButtons.Speed, 100 ).Velocity.X, 0.01f );
		Assert.AreEqual( settings.WalkSpeed * settings.DuckedSpeed, Hold( movement, Start(), PlayerButtons.Forward | PlayerButtons.Duck, 100 ).Velocity.X, 0.01f );
	}

	[TestMethod]
	public void LowStepsAreClimbedAndHighOnesAreNot()
	{
		Assert.AreEqual( 16, Hold( MakeWorld( Box( 100, 1000, 16 ) ), Start(), PlayerButtons.Forward, 80 ).Origin.Z, 0.1f );

		var blocked = Hold( MakeWorld( Box( 100, 1000, 20 ) ), Start(), PlayerButtons.Forward, 80 );
		Assert.AreEqual( 0, blocked.Origin.Z, 0.1f );
		Assert.AreEqual( 100 - 16, blocked.Origin.X, 0.1f );
	}

	[TestMethod]
	public void JumpingNeedsTheKeyToBePressedAgain()
	{
		var movement = MakeWorld();
		var state = Start();
		var top = 0f;
		var landings = 0;

		for ( var i = 0; i < 200; i++ )
		{
			var next = Hold( movement, state, PlayerButtons.Jump, 1 );
			landings += next.IsOnGround && !state.IsOnGround ? 1 : 0;
			top = MathF.Max( top, next.Origin.Z );
			state = next;
		}

		Assert.AreEqual( settings.JumpPower * settings.JumpPower / (2 * settings.Gravity), top, 1.6f );
		Assert.AreEqual( 1, landings );
	}

	[TestMethod]
	public void DuckedPlayersStayDuckedUnderCeilings()
	{
		var movement = MakeWorld( ConvexShape.FromBox( new Vector( 50, -500, 50 ), new Vector( 1000, 500, 80 ), Vector.Zero, Quaternion.Identity ) );
		var under = Hold( movement, Start(), PlayerButtons.Forward | PlayerButtons.Duck, 200 );
		Assert.IsTrue( under.Origin.X > 100 );
		Assert.IsTrue( Hold( movement, under, default, 50 ).IsDucked );
		Assert.IsFalse( Hold( MakeWorld(), under, default, 50 ).IsDucked );
	}

	private static MoveState Start()
	{
		return new MoveState { Type = MoveType.Walk, IsOnGround = true, Grip = 1, Origin = new Vector( 0, 0, 0.03125f ) };
	}

	private static MoveState Hold( PlayerMovement movement, MoveState state, PlayerButtons buttons, int ticks )
	{
		for ( var i = 0; i < ticks; i++ )
		{
			state = movement.Run( state, new UserCommand { Buttons = buttons, Forward = buttons.HasFlag( PlayerButtons.Forward ) ? 10000 : 0 }, settings, TICK );
		}

		return state;
	}

	private static ConvexShape Box( float from, float to, float height )
	{
		return ConvexShape.FromBox( new Vector( from, -500, 0 ), new Vector( to, 500, height ), Vector.Zero, Quaternion.Identity );
	}

	// returns movement over a floor and whatever else is given
	private static PlayerMovement MakeWorld( params ConvexShape[] shapes )
	{
		ConvexShape[] all = [ConvexShape.FromBox( new Vector( -5000, -5000, -10 ), new Vector( 5000, 5000, 0 ), Vector.Zero, Quaternion.Identity ), .. shapes];

		return new PlayerMovement( ( start, end, half ) =>
		{
			var trace = new MoveTrace( end );

			foreach ( var shape in all )
			{
				shape.Clip( ref trace, start, end, half );
			}

			return trace;
		}, _ => false );
	}

	[TestMethod]
	public void LinesFindWhatTheyPass()
	{
		var random = new Random( 5 );
		var grid = new BoxGrid<int>();
		var boxes = new List<(Vector Low, Vector High)>();

		Vector Pick( float size )
		{
			return new Vector( random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f ) * size;
		}

		for ( var i = 0; i < 400; i++ )
		{
			var (place, size) = (Pick( 8000 ), Vector.Abs( Pick( i % 20 == 0 ? 9000 : 300 ) ));
			boxes.Add( (place - size, place + size) );
			grid.Add( i, place - size, place + size );
		}

		for ( var i = 0; i < 200; i++ )
		{
			var (start, end, half) = (Pick( 9000 ), Pick( 9000 ), Vector.Abs( Pick( 60 ) ));

			if ( i % 10 == 0 )
				end = start with { Z = end.Z };

			var found = grid.FindAlong( start, end, half );
			Assert.AreEqual( found.Count, found.Distinct().Count() );

			for ( var step = 0; step <= 500; step++ )
			{
				var place = Vector.Lerp( start, end, step / 500f );

				for ( var box = 0; box < boxes.Count; box++ )
				{
					var (low, high) = (boxes[box].Low - half, boxes[box].High + half);

					if ( Vector.Clamp( place, low, high ) == place )
						Assert.IsTrue( found.Contains( box ), $"line {i} passes box {box}" );
				}
			}
		}
	}
}
