using System;
using Vector = System.Numerics.Vector3;

// changes the particles of a system for one step, where a strength below 1 does so only in part
public delegate void ParticleOperator( ParticleSimulation system, float seconds, float strength );

// how particles can change while they last, by the names valve's particle files use
public static class ParticleOperators
{
	private const float DRAG_TICK = 30;
	private const float LONGEST_CYCLE = 1e6f;

	private static readonly Dictionary<string, Func<DmxElement, int, ParticleOperator>> KINDS = new( StringComparer.OrdinalIgnoreCase )
	{
		["Movement Basic"] = Move,
		["Movement Lock to Control Point"] = Follow,
		["Movement Lock to Bone"] = Follow,
		["Movement Dampen Relative to Control Point"] = Dampen,
		["Movement Rotate Particle Around Axis"] = Orbit,
		["Movement Max Velocity"] = LimitVelocity,
		["Lifespan Decay"] = ( _, _ ) => Each( ( system, particle, _, _ ) => particle.IsDead |= system.GetAge( particle ) >= particle.Life ),
		["Alpha Fade and Decay"] = FadeAndDie,
		["Alpha Fade In Random"] = ( values, salt ) => Fade( values, salt, "in" ),
		["Alpha Fade Out Random"] = ( values, salt ) => Fade( values, salt, "out" ),
		["Radius Scale"] = Grow,
		["Color Fade"] = Recolour,
		["Rotation Basic"] = ( _, _ ) => Each( ( _, particle, seconds, strength ) => particle.Rotation += particle.RotationSpeed * seconds * strength ),
		["Rotation Spin Roll"] = ( values, _ ) => Spin( values, ( particle, turn ) => particle.Rotation += turn ),
		["Rotation Spin Yaw"] = ( values, _ ) => Spin( values, ( particle, turn ) => particle.Yaw += turn ),
		["Oscillate Scalar"] = SwingScalar,
		["Oscillate Vector"] = SwingVector,
		["Noise Scalar"] = AddNoise,
		["Noise Vector"] = AddNoise,
		["Cull when crossing sphere"] = CullSphere,
		["Cull when crossing plane"] = CullPlane,
		["Cull Random"] = CullSome,
		["Remap Distance to Control Point to Scalar"] = RemapDistance,
		["Remap Dot Product to Scalar"] = RemapDot,
		["Remap Control Point to Scalar"] = RemapPoint,
		["Set child control points from particle positions"] = SetChildPoints,
		["Set Control Point Positions"] = SetPoints,
		["Set Control Point To Particles' Center"] = SetPointToCentre,
		["Set Control Point to Impact Point"] = SetPointToImpact
	};

	// returns what a function of a file does, or null if there is no such function here
	public static ParticleOperator Find( DmxElement values, int salt )
	{
		return KINDS.GetValueOrDefault( values.GetText( "functionName" ) )?.Invoke( values, salt );
	}

	// returns how much a function counts at a time of its system, as it can be faded in and out
	public static float GetStrength( DmxElement values, float time )
	{
		var period = values.GetFloat( "operator fade oscillate" );
		var (start, full) = (values.GetFloat( "operator start fadein" ), values.GetFloat( "operator end fadein" ));
		var (wanes, end) = (values.GetFloat( "operator start fadeout" ), values.GetFloat( "operator end fadeout" ));

		if ( period > 0 )
			time = time / period % 1;

		if ( time < start || end > 0 && time > end )
			return 0;

		var strength = time < full && full > start ? (time - start) / (full - start) : 1;
		return time > wanes && end > wanes ? strength * (end - time) / (end - wanes) : strength;
	}

	// returns what turns a value within a function's range of inputs into the output it stands for
	public static Action<FileParticle, float> ReadOutput( DmxElement values )
	{
		var low_name = new[] { "input minimum", "distance minimum", "input minimum (-1 to 1)" }.FirstOrDefault( values.Values.ContainsKey, "" );
		var high_name = low_name.Replace( "minimum", "maximum" );
		var (from, to) = (values.GetFloat( low_name ), values.GetFloat( high_name, 1 ));
		var field = (ParticleField)values.GetInt( "output field", 3 );
		var is_first = values.GetBool( "output is scalar of initial random range" );
		var is_current = values.GetBool( "output is scalar of current value" );
		var is_only_inside = values.GetBool( "only active within specified input range" ) || values.GetBool( "only active within specified distance" );
		var unit = is_first || is_current ? 1 : ParticleFields.GetUnit( field );
		var (low, high) = (values.GetFloat( "output minimum" ) * unit, values.GetFloat( "output maximum", 1 ) * unit);

		return ( particle, value ) =>
		{
			if ( is_only_inside && (value < from || value > to) )
				return;

			var result = ParticleMath.Remap( value, from, to, low, high );

			if ( is_first && particle.FirstRadius != 0 )
				result *= field switch { ParticleField.Radius => particle.FirstRadius, ParticleField.Alpha => particle.FirstAlpha, _ => ParticleFields.Get( particle, field ) };
			else if ( is_first || is_current )
				result *= ParticleFields.Get( particle, field );

			ParticleFields.Set( particle, field, result );
		};
	}

	private static ParticleOperator Each( Action<ParticleSimulation, FileParticle, float, float> change )
	{
		return ( system, seconds, strength ) =>
		{
			foreach ( var particle in system.Particles )
			{
				change( system, particle, seconds, strength );
			}
		};
	}

	private static ParticleOperator Move( DmxElement values, int salt )
	{
		var gravity = values.GetVector( "gravity" );
		var keeps = Math.Clamp( 1 - Math.Max( 0, values.GetFloat( "drag" ) ), 0, 1 );
		var passes = Math.Clamp( values.GetInt( "max constraint passes", 3 ), 1, 8 );

		return ( system, seconds, strength ) =>
		{
			var speed = seconds / system.LastStep * MathF.Pow( keeps, seconds * DRAG_TICK );

			foreach ( var particle in system.Particles )
			{
				var pull = gravity;

				foreach ( var force in system.Forces )
				{
					pull += force( system, particle );
				}

				var place = particle.Position + ((particle.Position - particle.Previous) * speed + pull * seconds * seconds) * strength;
				(particle.Previous, particle.Position) = (particle.Position, place);
			}

			for ( var pass = 0; pass < passes && system.Constraints.Count > 0; pass++ )
			{
				var is_changed = false;

				foreach ( var constraint in system.Constraints )
				{
					foreach ( var particle in system.Particles )
					{
						is_changed |= constraint( system, particle );
					}
				}

				if ( !is_changed )
					break;
			}
		};
	}

	private static ParticleOperator Follow( DmxElement values, int salt )
	{
		var number = values.GetInt( "control_point_number" );
		var turns = values.GetBool( "lock rotation" );
		var range = values.GetFloat( "distance fade range" );
		var (start_low, start_high) = (values.GetFloat( "start_fadeout_min", values.GetFloat( "lifetime fade start", 1 ) ), values.GetFloat( "start_fadeout_max", values.GetFloat( "lifetime fade start", 1 ) ));
		var (end_low, end_high) = (values.GetFloat( "end_fadeout_min", values.GetFloat( "lifetime fade end", 1 ) ), values.GetFloat( "end_fadeout_max", values.GetFloat( "lifetime fade end", 1 ) ));
		var (start_bend, end_bend) = (values.GetFloat( "start_fadeout_exponent", 1 ), values.GetFloat( "end_fadeout_exponent", 1 ));
		Vector? last_angles = null;

		return ( system, seconds, strength ) =>
		{
			var point = system.GetPoint( number );
			var change = point.Position - point.Previous;
			var is_turned = turns && last_angles is { } old && old != point.Angles;
			var before = last_angles ?? point.Angles;
			last_angles = point.Angles;

			if ( change == Vector.Zero && !is_turned )
				return;

			foreach ( var particle in system.Particles )
			{
				// it was made where the point is now
				if ( system.GetAge( particle ) <= seconds * 1.01f )
					continue;

				var start = particle.GetRandom( salt, start_low, start_high, start_bend );
				var end = particle.GetRandom( salt + 1, end_low, end_high, end_bend );
				var share = strength * (1 - ParticleMath.Remap( system.GetAge( particle ) / particle.Life, start, end, 0, start >= 1 ? 0 : 1 ));

				if ( range > 0 )
					share *= 1 - Math.Clamp( Vector.Distance( particle.Position, point.Position ) / range, 0, 1 );

				particle.Position = Carry( particle.Position, share );
				particle.Previous = Carry( particle.Previous, share );
			}

			Vector Carry( Vector place, float share )
			{
				var moved = is_turned ? point.Position + SourceMath.Rotate( SourceMath.Unrotate( place - point.Previous, before ), point.Angles ) : place + change;
				return Vector.Lerp( place, moved, share );
			}
		};
	}

	private static ParticleOperator Dampen( DmxElement values, int salt )
	{
		var number = values.GetInt( "control_point_number" );
		var range = values.GetFloat( "falloff range", 100 );
		var scale = values.GetFloat( "dampen scale", 1 );

		return Each( ( system, particle, _, strength ) =>
		{
			var distance = Vector.Distance( particle.Position, system.GetPoint( number ).Position );

			if ( distance < range )
				particle.Position = Vector.Lerp( particle.Previous, particle.Position, 1 - (1 - distance / range) * Math.Clamp( scale, 0, 1 ) * strength );
		} );
	}

	private static ParticleOperator Orbit( DmxElement values, int salt )
	{
		var axis = SourceMath.Normalize( values.GetVector( "Rotation Axis", Vector.UnitZ ) );
		var rate = SourceMath.ToRadians( values.GetFloat( "Rotation Rate", 180 ) );
		var number = values.GetInt( "Control Point" );
		var is_local = values.GetBool( "Use Local Space" );

		return Each( ( system, particle, seconds, strength ) =>
		{
			var point = system.GetPoint( number );
			var turn = System.Numerics.Quaternion.CreateFromAxisAngle( is_local ? SourceMath.Rotate( axis, point.Angles ) : axis, rate * seconds * strength );
			particle.Position = point.Position + Vector.Transform( particle.Position - point.Position, turn );
			particle.Previous = point.Position + Vector.Transform( particle.Previous - point.Position, turn );
		} );
	}

	private static ParticleOperator LimitVelocity( DmxElement values, int salt )
	{
		var most = values.GetFloat( "Maximum Velocity" );

		return Each( ( _, particle, seconds, _ ) =>
		{
			var step = particle.Position - particle.Previous;

			if ( step.Length() > most * seconds )
				particle.Position = particle.Previous + SourceMath.Normalize( step ) * most * seconds;
		} );
	}

	private static ParticleOperator FadeAndDie( DmxElement values, int salt )
	{
		var (first, last) = (values.GetFloat( "start_alpha", 1 ), values.GetFloat( "end_alpha" ));
		var (in_start, in_end) = (values.GetFloat( "start_fade_in_time" ), values.GetFloat( "end_fade_in_time", 0.5f ));
		var (out_start, out_end) = (values.GetFloat( "start_fade_out_time", 0.5f ), values.GetFloat( "end_fade_out_time", 1 ));

		return Each( ( system, particle, _, _ ) =>
		{
			var share = system.GetAge( particle ) / particle.Life;
			particle.IsDead |= share >= 1;

			if ( share < in_end && share >= in_start )
				particle.Alpha = particle.FirstAlpha * ParticleMath.Remap( share, in_start, in_end, first, 1 );
			else if ( share >= out_start )
				particle.Alpha = particle.FirstAlpha * ParticleMath.Remap( share, out_start, out_end, 1, last );
			else
				particle.Alpha = particle.FirstAlpha;
		} );
	}

	// fades particles near the start or end of their life, which "in" and "out" stand for
	private static ParticleOperator Fade( DmxElement values, int salt, string way )
	{
		var (low, high) = (values.GetFloat( $"fade {way} time min", 0.25f ), values.GetFloat( $"fade {way} time max", 0.25f ));
		var bend = values.GetFloat( $"fade {way} time exponent", 1 );
		var is_share = values.GetBool( "proportional 0/1", true );
		var eases = values.GetBool( "ease in and out", true );
		var bias = values.GetFloat( "fade bias", 0.5f );

		return Each( ( system, particle, _, strength ) =>
		{
			var time = particle.GetRandom( salt, low, high, bend );
			var age = is_share ? system.GetAge( particle ) / particle.Life : system.GetAge( particle );

			if ( way == "out" )
				age = (is_share ? 1 : particle.Life) - age;

			if ( age >= time || time <= 0 )
				return;

			var share = Math.Clamp( age / time, 0, 1 );
			share = eases ? ParticleMath.Ease( share ) : ParticleMath.Bias( share, 1 - bias );
			particle.Alpha = Mix( particle.Alpha, particle.FirstAlpha * share, strength );
		} );
	}

	private static float Mix( float from, float to, float share )
	{
		return from + (to - from) * share;
	}

	private static ParticleOperator Grow( DmxElement values, int salt )
	{
		var (start, end) = (values.GetFloat( "start_time" ), values.GetFloat( "end_time", 1 ));
		var (from, to) = (values.GetFloat( "radius_start_scale", 1 ), values.GetFloat( "radius_end_scale", 1 ));
		var eases = values.GetBool( "ease_in_and_out" );
		var bias = values.GetFloat( "scale_bias", 0.5f );

		return Each( ( system, particle, _, strength ) =>
		{
			var time = system.GetAge( particle ) / particle.Life;

			if ( time < start || end <= start )
				return;

			var share = Math.Min( 1, (time - start) / (end - start) );
			share = eases ? ParticleMath.Ease( share ) : ParticleMath.Bias( share, bias );
			particle.Radius = Mix( particle.Radius, particle.FirstRadius * Mix( from, to, share ), strength );
		} );
	}

	private static ParticleOperator Recolour( DmxElement values, int salt )
	{
		var colour = values.GetColour( "color_fade" ).Colour;
		var (start, end) = (values.GetFloat( "fade_start_time" ), values.GetFloat( "fade_end_time", 1 ));
		var eases = values.GetBool( "ease_in_and_out", true );

		return Each( ( system, particle, _, strength ) =>
		{
			var time = system.GetAge( particle ) / particle.Life;

			if ( time < start )
				return;

			var share = ParticleMath.Remap( time, start, end, 0, 1 );
			particle.Colour = Vector.Lerp( particle.Colour, Vector.Lerp( particle.FirstColour, colour, eases ? ParticleMath.Ease( share ) : share ), strength );
		} );
	}

	private static ParticleOperator Spin( DmxElement values, Action<FileParticle, float> turn )
	{
		var rate = SourceMath.ToRadians( values.GetFloat( "spin_rate_degrees" ) ) * MathF.Tau;
		var least = SourceMath.ToRadians( values.GetFloat( "spin_rate_min" ) ) * MathF.Tau;
		var stop = values.GetFloat( "spin_stop_time" );

		return Each( ( system, particle, seconds, strength ) =>
		{
			var left = stop <= 0 ? 1 : Math.Max( 0, 1 - system.GetAge( particle ) / particle.Life / stop );
			turn( particle, MathF.CopySign( Math.Max( MathF.Abs( rate ) * left, least ), rate ) * seconds * strength );
		} );
	}

	// returns what says how far along a swing a particle is from -1 to 1 for a rate, or null while it rests
	private static Func<ParticleSimulation, FileParticle, float, float?> ReadSwing( DmxElement values, int salt )
	{
		var (start_low, start_high) = (values.GetFloat( "start time min" ), values.GetFloat( "start time max" ));
		var (end_low, end_high) = (values.GetFloat( "end time min", 1 ), values.GetFloat( "end time max", 1 ));
		var (is_share, is_window_share) = (values.GetBool( "proportional 0/1", true ), values.GetBool( "start/end proportional", true ));
		var (multiplier, phase) = (values.GetFloat( "oscillation multiplier", 2 ), values.GetFloat( "oscillation start phase", 0.5f ));

		return ( system, particle, frequency ) =>
		{
			var age = system.GetAge( particle );
			var share = age / particle.Life;
			var window = is_window_share ? share : age;

			if ( window < particle.GetRandom( salt, start_low, start_high ) || window >= particle.GetRandom( salt + 1, end_low, end_high ) )
				return null;

			return MathF.Sin( MathF.PI * (multiplier * frequency * (is_share ? share : age) % LONGEST_CYCLE + phase) );
		};
	}

	private static ParticleOperator SwingScalar( DmxElement values, int salt )
	{
		var swing = ReadSwing( values, salt );
		var field = (ParticleField)values.GetInt( "oscillation field", 7 );
		var unit = ParticleFields.GetUnit( field );
		var (slow, fast) = (values.GetFloat( "oscillation frequency min", 1 ), values.GetFloat( "oscillation frequency max", 1 ));
		var (low, high) = (values.GetFloat( "oscillation rate min" ) * unit, values.GetFloat( "oscillation rate max" ) * unit);

		return Each( ( system, particle, seconds, strength ) =>
		{
			if ( swing( system, particle, particle.GetRandom( salt + 2, slow, fast ) ) is { } value )
				ParticleFields.Set( particle, field, ParticleFields.Get( particle, field ) + value * particle.GetRandom( salt + 3, low, high ) * seconds * strength );
		} );
	}

	private static ParticleOperator SwingVector( DmxElement values, int salt )
	{
		var swing = ReadSwing( values, salt );
		var field = (ParticleField)values.GetInt( "oscillation field" );
		var (slow, fast) = (values.GetVector( "oscillation frequency min", Vector.One ), values.GetVector( "oscillation frequency max", Vector.One ));
		var (low, high) = (values.GetVector( "oscillation rate min" ), values.GetVector( "oscillation rate max" ));

		return Each( ( system, particle, seconds, strength ) =>
		{
			var frequency = Pick( particle, salt + 2, slow, fast );
			var rate = Pick( particle, salt + 5, low, high );
			var way = new Vector( swing( system, particle, frequency.X ) ?? 0, swing( system, particle, frequency.Y ) ?? 0, swing( system, particle, frequency.Z ) ?? 0 );
			ParticleFields.Add( particle, field, way * rate * seconds * strength );
		} );
	}

	private static Vector Pick( FileParticle particle, int salt, Vector low, Vector high )
	{
		return new Vector( particle.GetRandom( salt, low.X, high.X ), particle.GetRandom( salt + 1, low.Y, high.Y ), particle.GetRandom( salt + 2, low.Z, high.Z ) );
	}

	private static ParticleOperator AddNoise( DmxElement values, int salt )
	{
		var field = (ParticleField)values.GetInt( "output field", 3 );
		var scale = values.GetFloat( "noise coordinate scale", 0.1f );
		var is_vector = values.GetText( "functionName" ).EndsWith( "Vector", StringComparison.OrdinalIgnoreCase );
		var (low, high) = (values.GetVector( "output minimum" ), values.GetVector( "output maximum" ));
		var (least, most) = (values.GetFloat( "output minimum" ), values.GetFloat( "output maximum", 1 ));

		return Each( ( system, particle, _, strength ) =>
		{
			var place = particle.Position * scale;
			var share = (ParticleMath.GetNoise( place ) + 1) / 2;

			if ( !is_vector )
			{
				ParticleFields.Set( particle, field, Mix( ParticleFields.Get( particle, field ), Mix( least, most, share ) * ParticleFields.GetUnit( field ), strength ) );
				return;
			}

			var other = (ParticleMath.GetNoise( place + new Vector( 100 ) ) + 1) / 2;
			var third = (ParticleMath.GetNoise( place + new Vector( 200 ) ) + 1) / 2;
			var value = low + (high - low) * new Vector( share, other, third );

			if ( field == ParticleField.Colour )
				particle.Colour = Vector.Lerp( particle.Colour, value, strength );
		} );
	}

	private static ParticleOperator CullSphere( DmxElement values, int salt )
	{
		var number = values.GetInt( "Control Point" );
		var offset = values.GetVector( "Control Point offset" );
		var distance = values.GetFloat( "Cull Distance" );
		var is_inside = values.GetBool( "Cull inside instead of outside" );
		return Each( ( system, particle, _, _ ) => particle.IsDead |= Vector.Distance( particle.Position, system.GetPoint( number ).Position + offset ) > distance != is_inside );
	}

	private static ParticleOperator CullPlane( DmxElement values, int salt )
	{
		var number = values.GetInt( "Control Point for point on plane" );
		var normal = values.GetVector( "Plane Normal", Vector.UnitZ );
		var distance = values.GetFloat( "Cull plane offset" );
		return Each( ( system, particle, _, _ ) => particle.IsDead |= Vector.Dot( particle.Position - system.GetPoint( number ).Position, normal ) < distance );
	}

	private static ParticleOperator CullSome( DmxElement values, int salt )
	{
		var share = values.GetFloat( "Cull Percentage", 0.5f );
		var (start, end, bend) = (values.GetFloat( "Cull Start Time" ), values.GetFloat( "Cull End Time", 1 ), values.GetFloat( "Cull Time Exponent", 1 ));
		return Each( ( system, particle, _, _ ) => particle.IsDead |= particle.GetRandom( salt ) < share && system.GetAge( particle ) / particle.Life > particle.GetRandom( salt + 1, start, end, bend ) );
	}

	private static ParticleOperator RemapDistance( DmxElement values, int salt )
	{
		var number = values.GetInt( "control point" );
		var write = ReadOutput( values );
		return Each( ( system, particle, _, _ ) => write( particle, Vector.Distance( particle.Position, system.GetPoint( number ).Position ) ) );
	}

	private static ParticleOperator RemapDot( DmxElement values, int salt )
	{
		var (first, second) = (values.GetInt( "first input control point" ), values.GetInt( "second input control point" ));
		var uses_way = values.GetBool( "use particle velocity for first input" );
		var write = ReadOutput( values );

		return Each( ( system, particle, _, _ ) =>
		{
			var way = uses_way ? SourceMath.Normalize( particle.Position - particle.Previous ) : SourceMath.GetAxes( system.GetPoint( first ).Angles ).Forward;
			write( particle, Vector.Dot( way, SourceMath.GetAxes( system.GetPoint( second ).Angles ).Forward ) );
		} );
	}

	private static ParticleOperator RemapPoint( DmxElement values, int salt )
	{
		var number = values.GetInt( "input control point number" );
		var axis = values.GetInt( "input field 0-2 X/Y/Z" );
		var write = ReadOutput( values );

		return Each( ( system, particle, _, _ ) =>
		{
			var position = system.GetPoint( number ).Position;
			write( particle, axis switch { 1 => position.Y, 2 => position.Z, _ => position.X } );
		} );
	}

	private static ParticleOperator SetChildPoints( DmxElement values, int salt )
	{
		var group = values.GetInt( "Group ID to affect" );
		var first = values.GetInt( "First control point to set" );
		var count = Math.Clamp( values.GetInt( "# of control points to set", 1 ), 0, ParticleSimulation.MAX_POINTS );
		var skipped = Math.Max( 0, values.GetInt( "first particle to copy" ) );

		return ( system, _, _ ) =>
		{
			foreach ( var child in system.Children.Where( child => child.Group == group ) )
			{
				for ( var i = 0; i < count && skipped + i < system.Particles.Count; i++ )
				{
					child.SetOwnPoint( first + i, system.Particles[skipped + i].Position );
				}
			}
		};
	}

	private static ParticleOperator SetPoints( DmxElement values, int salt )
	{
		var is_world = values.GetBool( "Set positions in world space" );
		var parent = values.GetInt( "Control Point to offset positions from" );
		var places = new[] { "First", "Second", "Third", "Fourth" }.Select( name => (Number: values.GetInt( $"{name} Control Point Number", -1 ), Place: values.GetVector( $"{name} Control Point Location" )) ).Where( pair => pair.Number >= 0 ).ToList();

		return ( system, _, _ ) =>
		{
			var point = system.GetPoint( parent );

			foreach ( var (number, place) in places )
			{
				system.SetOwnPoint( number, is_world ? place : point.Position + SourceMath.Rotate( place, point.Angles ) );
			}
		};
	}

	private static ParticleOperator SetPointToCentre( DmxElement values, int salt )
	{
		var number = values.GetInt( "Control Point Number to Set", 1 );
		var offset = values.GetVector( "Center Offset" );

		return ( system, _, _ ) =>
		{
			if ( system.Particles.Count > 0 )
				system.SetOwnPoint( number, system.Particles.Aggregate( Vector.Zero, ( sum, particle ) => sum + particle.Position ) / system.Particles.Count + offset );
		};
	}

	private static ParticleOperator SetPointToImpact( DmxElement values, int salt )
	{
		var (from, to) = (values.GetInt( "Control Point to Trace From", 1 ), values.GetInt( "Control Point to Set", 1 ));
		var way = values.GetVector( "Trace Direction Override" );
		var length = values.GetFloat( "Max Trace Length", 1024 );
		var gap = values.GetFloat( "Offset End Point Amount" );
		var rate = values.GetFloat( "Trace Update Rate", 0.5f );
		var next = 0f;

		return ( system, _, _ ) =>
		{
			if ( system.Time < next )
				return;

			next = system.Time + rate;
			var point = system.GetPoint( from );
			var direction = way == Vector.Zero ? SourceMath.GetAxes( point.Angles ).Forward : SourceMath.Normalize( way );
			var end = point.Position + direction * length;
			system.SetOwnPoint( to, (system.World.Trace( point.Position, end )?.Position ?? end) - direction * gap );
		};
	}
}
