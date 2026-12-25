using System;
using Vector = System.Numerics.Vector3;

// gives a new particle some of what it starts with
public delegate void ParticleInitializer( ParticleSimulation system, FileParticle particle );

// what particles can start with, by the names valve's particle files use
public static class ParticleInitializers
{
	private const string POINT = "control_point_number";
	private const string SPACED_POINT = "control point number";
	private const string BLOCKER = "PRECIPITATIONBLOCKER";
	private const float ROOF_REACH = 4096;
	private const float TINT_SOFTNESS = 0.0001f;

	private static readonly Dictionary<string, Func<DmxElement, int, ParticleInitializer>> KINDS = new( StringComparer.OrdinalIgnoreCase )
	{
		["Position Within Sphere Random"] = InSphere,
		["Position Within Box Random"] = InBox,
		["Position Along Path Sequential"] = ( values, _ ) => OnPath( values, true ),
		["Position Along Path Random"] = ( values, _ ) => OnPath( values, false ),
		["Position In CP Hierarchy"] = BetweenPoints,
		["Position on Model Random"] = OnModel,
		["Position From Parent Particles"] = ( _, _ ) => OnParent( Vector.Zero, Vector.Zero ),
		["Position from Parent Cache"] = ( values, _ ) => OnParent( values.GetVector( "Local Offset Min" ), values.GetVector( "Local Offset Max" ) ),
		["Position Modify Offset Random"] = Offset,
		["Position Modify Warp Random"] = Warp,
		["Velocity Random"] = AddRandomVelocity,
		["Velocity Noise"] = AddNoiseVelocity,
		["Velocity Inherit from Control Point"] = InheritVelocity,
		["Lifetime Random"] = ( values, _ ) => Range( values, "lifetime_min", "lifetime_max", "lifetime_random_exponent", 0, ( particle, value ) => particle.Life = value ),
		["lifetime from sequence"] = LiveForSequence,
		["Lifetime from Time to Impact"] = LiveUntilImpact,
		["Cull relative to Ray Trace Environment"] = CullCovered,
		["Lifetime Pre-Age Noise"] = AgeByNoise,
		["Radius Random"] = ( values, _ ) => Range( values, "radius_min", "radius_max", "radius_random_exponent", 1, ( particle, value ) => particle.Radius = value ),
		["Alpha Random"] = ( values, _ ) => Range( values, "alpha_min", "alpha_max", "alpha_random_exponent", byte.MaxValue, ( particle, value ) => particle.Alpha = value / byte.MaxValue ),
		["Trail Length Random"] = ( values, _ ) => Range( values, "length_min", "length_max", "length_random_exponent", 0.1f, ( particle, value ) => particle.TrailLength = value ),
		["Color Random"] = Tint,
		["Color Lit Per Particle"] = Tint,
		["Rotation Random"] = ( values, _ ) => Turn( values, "rotation_initial", "rotation_offset_min", "rotation_offset_max", "rotation_random_exponent", 360, ( particle, value ) => particle.Rotation += value ),
		["Rotation Yaw Random"] = ( values, _ ) => Turn( values, "yaw_initial", "yaw_offset_min", "yaw_offset_max", "yaw_random_exponent", 360, ( particle, value ) => particle.Yaw += value ),
		["Rotation Speed Random"] = ( values, _ ) => Turn( values, "rotation_speed_constant", "rotation_speed_random_min", "rotation_speed_random_max", "rotation_speed_random_exponent", 360, ( particle, value ) => particle.RotationSpeed += value ),
		["Rotation Yaw Flip Random"] = Flip,
		["Sequence Random"] = ( values, _ ) => Pick( values, ( particle, value ) => particle.Sequence = value ),
		["Sequence Two Random"] = ( values, _ ) => Pick( values, ( particle, value ) => particle.SecondSequence = value ),
		["remap initial scalar"] = RemapScalar,
		["Remap Noise to Scalar"] = RemapNoise,
		["Remap Control Point to Scalar"] = RemapPoint,
		["Remap Initial Distance to Control Point to Scalar"] = RemapDistance
	};

	// returns what a function of a file does, or null if there is no such function here
	public static ParticleInitializer Find( DmxElement values, int salt )
	{
		return KINDS.GetValueOrDefault( values.GetText( "functionName" ) )?.Invoke( values, salt );
	}

	// returns true for functions that build on what others give a particle first
	public static bool NeedsOthers( DmxElement values )
	{
		return values.GetText( "functionName" ).Equals( "lifetime from sequence", StringComparison.OrdinalIgnoreCase ) || values.GetBool( "offset proportional to radius 0/1" );
	}

	private static ParticleInitializer Range( DmxElement values, string low, string high, string exponent, float standard, Action<FileParticle, float> set )
	{
		var (from, to, bend) = (values.GetFloat( low, standard ), values.GetFloat( high, standard ), values.GetFloat( exponent, 1 ));
		return ( system, particle ) => set( particle, system.GetRandom( from, to, bend ) );
	}

	private static ParticleInitializer Turn( DmxElement values, string start, string low, string high, string exponent, float standard, Action<FileParticle, float> add )
	{
		var flips = values.GetBool( "randomly_flip_direction", start == "rotation_speed_constant" );
		var first = values.GetFloat( start );
		var (from, to, bend) = (values.GetFloat( low ), values.GetFloat( high, standard ), values.GetFloat( exponent, 1 ));

		return ( system, particle ) =>
		{
			var turn = first + system.GetRandom( from, to, bend );
			add( particle, SourceMath.ToRadians( flips && system.GetRandom() < 0.5f ? -turn : turn ) );
		};
	}

	private static ParticleInitializer Pick( DmxElement values, Action<FileParticle, int> set )
	{
		var (from, to) = (values.GetInt( "sequence_min" ), values.GetInt( "sequence_max" ));
		return ( system, particle ) => set( particle, (int)MathF.Floor( system.GetRandom( from, to + 1 ) ) );
	}

	private static ParticleInitializer Flip( DmxElement values, int salt )
	{
		var share = values.GetFloat( "Flip Percentage", 0.5f );

		return ( system, particle ) =>
		{
			if ( system.GetRandom() < share )
				particle.Yaw += MathF.PI;
		};
	}

	private static ParticleInitializer InSphere( DmxElement values, int salt )
	{
		var number = values.GetInt( POINT );
		var (near, far) = (values.GetFloat( "distance_min" ), values.GetFloat( "distance_max" ));
		var bias = values.GetVector( "distance_bias", Vector.One );
		var one_sided = values.GetVector( "distance_bias_absolute_value" );
		var is_local = values.GetBool( "bias in local system" );
		var (slow, fast, bend) = (values.GetFloat( "speed_min" ), values.GetFloat( "speed_max" ), values.GetFloat( "speed_random_exponent", 1 ));
		var (low, high) = (values.GetVector( "speed_in_local_coordinate_system_min" ), values.GetVector( "speed_in_local_coordinate_system_max" ));
		var spreads = values.GetBool( "randomly distribute to highest supplied Control Point" );
		var scale_point = values.GetInt( "scale cp (distance/speed/local speed)", -1 );

		return ( system, particle ) =>
		{
			var index = spreads ? (int)system.GetRandom( number, Math.Max( number, system.HighestPoint ) + 1 ) : number;
			var point = system.GetPoint( index );
			var scale = scale_point >= 0 ? system.GetPoint( scale_point ).Position : Vector.One;
			var way = system.GetWay( out var length ) * bias;

			way = new Vector( one_sided.X != 0 ? MathF.Abs( way.X ) : way.X, one_sided.Y != 0 ? MathF.Abs( way.Y ) : way.Y, one_sided.Z != 0 ? MathF.Abs( way.Z ) : way.Z );
			way = SourceMath.Normalize( way );

			if ( is_local )
				way = SourceMath.Rotate( way, point.Angles );

			var velocity = way * system.GetRandom( slow, fast, bend ) * scale.Y + SourceMath.Rotate( system.GetRandom( low, high ), point.Angles ) * scale.Z;
			particle.Position = point.Position + way * (near + (far - near) * length) * scale.X;
			particle.Previous = particle.Position - velocity * system.LastStep;
		};
	}

	private static ParticleInitializer InBox( DmxElement values, int salt )
	{
		var number = values.GetInt( SPACED_POINT );
		var (low, high) = (values.GetVector( "min" ), values.GetVector( "max" ));
		var is_local = values.GetBool( "use local space" );

		return ( system, particle ) =>
		{
			var point = system.GetPoint( number );
			var offset = system.GetRandom( low, high );
			particle.Position = particle.Previous = point.Position + (is_local ? SourceMath.Rotate( offset, point.Angles ) : offset);
		};
	}

	private static ParticleInitializer OnPath( DmxElement values, bool is_ordered )
	{
		var (from, to) = (values.GetInt( "start control point number" ), values.GetInt( "end control point number" ));
		var path = ReadPath( values );
		var reach = values.GetFloat( "maximum distance" );
		var steps = Math.Max( 1, values.GetFloat( "particles to map from start to end", 100 ) );
		var loops = values.GetBool( "restart behavior (0 = bounce, 1 = loop )", true );
		var count = 0;

		return ( system, particle ) =>
		{
			var share = system.GetRandom();

			if ( is_ordered )
			{
				share = count++ / steps;
				share = loops ? share % (1 + 1 / steps) : 1 - MathF.Abs( share % 2 - 1 );
			}

			particle.Position = particle.Previous = path( system, from, to, share ) + system.GetWay( out var length ) * length * reach;
		};
	}

	// returns what gives a place on a bent line between two points
	private static Func<ParticleSimulation, int, int, float, Vector> ReadPath( DmxElement values )
	{
		var bulge = values.GetFloat( "bulge" );
		var middle = values.GetFloat( "mid point position", 0.5f );
		var follows = values.GetInt( "bulge control 0=random 1=orientation of start pnt 2=orientation of end point" );

		return ( system, from, to, share ) =>
		{
			var (start, end) = (system.GetPoint( from ), system.GetPoint( to ));
			var way = follows == 0 ? system.GetRandom( -Vector.One, Vector.One ) : SourceMath.GetAxes( follows == 1 ? start.Angles : end.Angles ).Forward;
			var bend = Vector.Lerp( start.Position, end.Position, middle ) + way * bulge;
			return Vector.Lerp( Vector.Lerp( start.Position, bend, share ), Vector.Lerp( bend, end.Position, share ), share );
		};
	}

	private static ParticleInitializer BetweenPoints( DmxElement values, int salt )
	{
		var first = values.GetInt( "start control point number" );
		var last = values.GetInt( "end control point number", 1 );
		var uses_highest = values.GetBool( "use highest supplied end point" );
		var path = ReadPath( values );
		var reach = values.GetFloat( "maximum distance" );
		var bias = values.GetVector( "distance_bias", Vector.One );

		return ( system, particle ) =>
		{
			var end = Math.Max( first + 1, uses_highest ? system.HighestPoint : last );
			var place = system.GetRandom( first, end );
			var index = (int)place;
			particle.Position = particle.Previous = path( system, index, index + 1, place - index ) + system.GetWay( out var length ) * bias * length * reach;
		};
	}

	private static ParticleInitializer OnModel( DmxElement values, int salt )
	{
		var number = values.GetInt( POINT );
		var bias = values.GetVector( "direction bias" );

		return ( system, particle ) =>
		{
			var point = system.GetPoint( number );
			var inside = system.GetRandom( point.Mins, point.Maxs );
			particle.Position = particle.Previous = point.Position + SourceMath.Rotate( inside, point.Angles ) + bias * system.GetRandom();
		};
	}

	private static ParticleInitializer OnParent( Vector low, Vector high )
	{
		return ( system, particle ) =>
		{
			if ( system.Parent?.Particles is not { Count: > 0 } others )
			{
				particle.IsDead = true;
				return;
			}

			particle.Position = particle.Previous = others[(int)system.GetRandom( 0, others.Count )].Position + system.GetRandom( low, high );
		};
	}

	private static ParticleInitializer Offset( DmxElement values, int salt )
	{
		var number = values.GetInt( POINT );
		var (low, high) = (values.GetVector( "offset min" ), values.GetVector( "offset max" ));
		var is_local = values.GetBool( "offset in local space 0/1" );
		var by_radius = values.GetBool( "offset proportional to radius 0/1" );

		return ( system, particle ) =>
		{
			var offset = system.GetRandom( low, high ) * (by_radius ? particle.Radius : 1);
			Shift( particle, is_local ? SourceMath.Rotate( offset, system.GetPoint( number ).Angles ) : offset );
		};
	}

	// moves a particle without making it go faster
	private static void Shift( FileParticle particle, Vector offset )
	{
		particle.Position += offset;
		particle.Previous += offset;
	}

	private static ParticleInitializer Warp( DmxElement values, int salt )
	{
		var number = values.GetInt( SPACED_POINT );
		var (low, high) = (values.GetVector( "warp min", Vector.One ), values.GetVector( "warp max", Vector.One ));
		var seconds = values.GetFloat( "warp transition time (treats min/max as start/end sizes)" );
		var start = values.GetFloat( "warp transition start time" );
		var is_reversed = values.GetBool( "reverse warp (0/1)" );

		return ( system, particle ) =>
		{
			var middle = system.GetPoint( number ).Position;
			var share = ParticleMath.Remap( system.Time, start, start + seconds, 0, 1 );
			var warp = seconds <= 0 ? system.GetRandom( low, high ) : Vector.Lerp( low, high, is_reversed ? 1 - share : share );
			particle.Position = middle + (particle.Position - middle) * warp;
			particle.Previous = middle + (particle.Previous - middle) * warp;
		};
	}

	private static ParticleInitializer AddRandomVelocity( DmxElement values, int salt )
	{
		var number = values.GetInt( POINT );
		var (slow, fast, bend) = (values.GetFloat( "random_speed_min" ), values.GetFloat( "random_speed_max" ), values.GetFloat( "random_speed_exponent", 1 ));
		var (low, high) = (values.GetVector( "speed_in_local_coordinate_system_min" ), values.GetVector( "speed_in_local_coordinate_system_max" ));

		return ( system, particle ) =>
		{
			var velocity = system.GetWay( out _ ) * system.GetRandom( slow, fast, bend ) + SourceMath.Rotate( system.GetRandom( low, high ), system.GetPoint( number ).Angles );
			particle.Previous -= velocity * system.LastStep;
		};
	}

	private static ParticleInitializer AddNoiseVelocity( DmxElement values, int salt )
	{
		var number = values.GetInt( "Control Point Number" );
		var is_local = values.GetBool( "Apply Velocity in Local Space (0/1)" );
		var (low, high) = (values.GetVector( "output minimum" ), values.GetVector( "output maximum", Vector.One ));
		var (folds, flips) = (values.GetVector( "Absolute Value" ), values.GetVector( "Invert Abs Value" ));
		var (space, time) = (values.GetFloat( "Spatial Noise Coordinate Scale", 0.01f ), values.GetFloat( "Time Noise Coordinate Scale", 1 ));
		var (shift, delay) = (values.GetVector( "Spatial Coordinate Offset" ), values.GetFloat( "Time Coordinate Offset" ));

		return ( system, particle ) =>
		{
			float Read( int axis, float from, float to, float is_folded, float is_flipped )
			{
				var place = particle.Position * space + shift + new Vector( system.Time * time + delay + axis * 100 );
				return from + (to - from) * Fold( ParticleMath.GetNoise( place ), is_folded != 0, is_flipped != 0 );
			}

			var velocity = new Vector( Read( 0, low.X, high.X, folds.X, flips.X ), Read( 1, low.Y, high.Y, folds.Y, flips.Y ), Read( 2, low.Z, high.Z, folds.Z, flips.Z ) );
			particle.Previous -= (is_local ? SourceMath.Rotate( velocity, system.GetPoint( number ).Angles ) : velocity) * system.LastStep;
		};
	}

	// returns noise as a share from 0 to 1
	private static float Fold( float noise, bool is_folded, bool is_flipped )
	{
		var share = is_folded ? MathF.Abs( noise ) : (noise + 1) / 2;
		return is_flipped && is_folded ? 1 - share : share;
	}

	private static ParticleInitializer InheritVelocity( DmxElement values, int salt )
	{
		var number = values.GetInt( SPACED_POINT );
		var scale = values.GetFloat( "velocity scale", 1 );

		return ( system, particle ) =>
		{
			var point = system.GetPoint( number );
			particle.Previous -= (point.Position - point.Previous) * scale;
		};
	}

	private static ParticleInitializer LiveForSequence( DmxElement values, int salt )
	{
		var rate = Math.Max( 0.01f, values.GetFloat( "Frames Per Second", 30 ) );
		return ( system, particle ) => particle.Life = system.GetSequenceLength( particle.Sequence ) / rate;
	}

	private static ParticleInitializer LiveUntilImpact( DmxElement values, int salt )
	{
		var reach = values.GetFloat( "maximum trace length", 1024 );

		return ( system, particle ) =>
		{
			var step = particle.Position - particle.Previous;
			var speed = step.Length() / system.LastStep;

			if ( speed > 0 && system.TryTrace() && system.World.Trace( particle.Position, particle.Position + SourceMath.Normalize( step ) * reach ) is { } hit )
				particle.Life = Vector.Distance( particle.Position, hit.Position ) / speed;
		};
	}

	// leaves out what would fall through a roof, for which maps with weather have shapes the client does not know
	private static ParticleInitializer CullCovered( DmxElement values, int salt )
	{
		var way = values.GetVector( "test direction", Vector.UnitZ );
		var is_unknown = values.GetText( "ray trace environment name" ) != BLOCKER || values.GetBool( "use velocity for test direction" );

		return ( system, particle ) =>
		{
			if ( !is_unknown && system.TryTrace() && system.World.Trace( particle.Position, particle.Position + way * ROOF_REACH ) is not null )
				particle.IsDead = true;
		};
	}

	private static ParticleInitializer AgeByNoise( DmxElement values, int salt )
	{
		var read = ReadNoise( values );
		var (low, high) = (values.GetFloat( "start age minimum" ), values.GetFloat( "start age maximum" ));
		return ( system, particle ) => particle.Life = Math.Max( 0, particle.Life * (1 - (low + (high - low) * read( system, particle ))) );
	}

	// returns what gives a share from 0 to 1 for where and when a particle is
	private static Func<ParticleSimulation, FileParticle, float> ReadNoise( DmxElement values )
	{
		var (space, time) = (values.GetFloat( "spatial noise coordinate scale", 0.001f ), values.GetFloat( "time noise coordinate scale", 0.1f ));
		var (shift, delay) = (values.GetVector( "spatial coordinate offset" ), values.GetFloat( "time coordinate offset" ));
		var (is_folded, is_flipped) = (values.GetBool( "absolute value" ), values.GetBool( "invert absolute value" ));
		return ( system, particle ) => Fold( ParticleMath.GetNoise( particle.Position * space + shift + new Vector( system.Time * time + delay ) ), is_folded, is_flipped );
	}

	private static ParticleInitializer Tint( DmxElement values, int salt )
	{
		var (first, second) = (values.GetColour( "color1" ).Colour, values.GetColour( "color2" ).Colour);
		var is_per_particle = values.GetText( "functionName" ).StartsWith( "Color Lit", StringComparison.OrdinalIgnoreCase );
		var share = is_per_particle ? values.GetFloat( "light bias" ) : values.GetFloat( "tint_perc" );
		var number = values.GetInt( "tint control point" );
		var (low, high) = (values.GetColour( "tint clamp min" ).Colour, values.GetColour( "tint clamp max" ).Colour);
		low = values.Values.ContainsKey( "tint clamp min" ) ? low : Vector.Zero;
		var strength = values.GetFloat( "light amplification amount", 1 );

		return ( system, particle ) =>
		{
			var colour = Vector.Lerp( first, second, system.GetRandom() );

			if ( share > TINT_SOFTNESS )
			{
				var light = system.GetLight( is_per_particle ? particle.Position : system.GetPoint( number ).Position ) * strength;
				colour = Vector.Lerp( colour, colour * Vector.Clamp( light, low, Vector.Max( low, high ) ), share );
			}

			particle.Colour = colour;
		};
	}

	private static ParticleInitializer RemapScalar( DmxElement values, int salt )
	{
		var input = (ParticleField)values.GetInt( "input field", 8 );
		var write = ReadOutput( values );
		return ( system, particle ) => write( system, particle, ParticleFields.Get( particle, input ) / ParticleFields.GetUnit( input ) );
	}

	private static ParticleInitializer RemapPoint( DmxElement values, int salt )
	{
		var number = values.GetInt( "input control point number" );
		var axis = values.GetInt( "input field 0-2 X/Y/Z" );
		var write = ReadOutput( values );

		return ( system, particle ) =>
		{
			var position = system.GetPoint( number ).Position;
			write( system, particle, axis switch { 1 => position.Y, 2 => position.Z, _ => position.X } );
		};
	}

	private static ParticleInitializer RemapDistance( DmxElement values, int salt )
	{
		var number = values.GetInt( "control point" );
		var write = ReadOutput( values );
		return ( system, particle ) => write( system, particle, Vector.Distance( system.GetPoint( number ).Position, particle.Position ) );
	}

	private static ParticleInitializer RemapNoise( DmxElement values, int salt )
	{
		var read = ReadNoise( values );
		var field = (ParticleField)values.GetInt( "output field", 3 );
		var unit = ParticleFields.GetUnit( field );
		var (low, high) = (values.GetFloat( "output minimum" ) * unit, values.GetFloat( "output maximum", 1 ) * unit);
		return ( system, particle ) => ParticleFields.Set( particle, field, low + (high - low) * read( system, particle ) );
	}

	// returns what turns a value within the function's range of inputs into the output it stands for
	private static Action<ParticleSimulation, FileParticle, float> ReadOutput( DmxElement values )
	{
		var (start, end) = (values.GetFloat( "emitter lifetime start time (seconds)", -1 ), values.GetFloat( "emitter lifetime end time (seconds)", -1 ));
		var write = ParticleOperators.ReadOutput( values );

		return ( system, particle, value ) =>
		{
			if ( start < 0 || end < 0 || system.Time >= start && system.Time < end )
				write( particle, value );
		};
	}
}
