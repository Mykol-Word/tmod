using System;
using Vector = System.Numerics.Vector3;

// a running particle system, which moves its particles the way source does
public sealed class ParticleSimulation
{
	public const int MAX_POINTS = 64;
	private const int MAX_PARTICLES = 5000;
	private const int MAX_DEPTH = 8;
	private const int MAX_CHILDREN = 32;
	private const int MAX_STEPS = 8;
	private const int MAX_TRACES = 64;
	private const float LONGEST_STEP = 0.1f;
	private const float SHORTEST_STEP = 0.0001f;
	private const float FIRST_STEP = 0.05f;

	// makes particles as time goes on
	private sealed class Emitter
	{
		public DmxElement Values { get; init; }
		public float Owed { get; set; }
		public bool IsDone { get; set; }
	}

	private readonly List<Emitter> emitters;
	private readonly List<ParticleInitializer> initializers = new();
	private readonly List<(DmxElement Values, ParticleOperator Operator)> operators = new();
	private readonly ParticlePoint[] points = new ParticlePoint[MAX_POINTS];
	private readonly bool[] is_own = new bool[MAX_POINTS];
	private readonly Random random = new();
	private readonly int limit;
	private readonly float longest;
	private float delay;
	private int next_id;
	private int traces;
	private bool is_stopped;

	public ParticleDefinition Definition { get; }
	public IParticleWorld World { get; }
	public ParticleSimulation Parent { get; }
	public int Group { get; }
	public List<FileParticle> Particles { get; } = new();
	public List<ParticleSimulation> Children { get; } = new();
	public List<ParticleForce> Forces { get; } = new();
	public List<ParticleConstraint> Constraints { get; } = new();

	// seconds since it started, and how long the last step was
	public float Time { get; private set; }
	public float LastStep { get; private set; } = FIRST_STEP;

	// the highest number of a point that was given
	public int HighestPoint { get; private set; }

	// returns how many frames one of its animations has
	public Func<int, int> GetSequenceLength { get; set; } = _ => 1;

	// true once there will be no more of it to see
	public bool IsOver => Particles.Count == 0 && (is_stopped || Time > 0 && emitters.All( emitter => emitter.IsDone )) && Children.All( child => child.IsOver );

	public ParticleSimulation( ParticleDefinition definition, IParticleWorld world, ParticleSimulation parent = null, float delay = 0, int depth = 0 )
	{
		Definition = definition;
		World = world;
		Parent = parent;
		this.delay = delay;
		var values = definition.Values;
		Group = values.GetInt( "group id" );
		limit = Math.Clamp( values.GetInt( "max_particles", 1000 ), 0, MAX_PARTICLES );
		longest = Math.Clamp( values.GetFloat( "maximum time step", LONGEST_STEP ), 0.01f, LONGEST_STEP );
		emitters = definition.Emitters.Where( IsKnownEmitter ).Select( emitter => new Emitter { Values = emitter } ).ToList();
		var salt = 0;

		foreach ( var function in definition.Initializers.OrderBy( ParticleInitializers.NeedsOthers ) )
		{
			Add( initializers, function, ParticleInitializers.Find( function, salt += 16 ) );
		}

		foreach ( var function in definition.Operators )
		{
			if ( ParticleOperators.Find( function, salt += 16 ) is { } found )
				operators.Add( (function, found) );
			else
				Report( function );
		}

		foreach ( var function in definition.Forces )
		{
			Add( Forces, function, ParticleForces.Find( function ) );
		}

		foreach ( var function in definition.Constraints )
		{
			Add( Constraints, function, ParticleForces.FindConstraint( function ) );
		}

		if ( depth >= MAX_DEPTH )
			return;

		foreach ( var (child, wait) in definition.Children.Take( MAX_CHILDREN >> depth ) )
		{
			Children.Add( new ParticleSimulation( child, world, this, wait, depth + 1 ) );
		}
	}

	private void Add<T>( List<T> list, DmxElement function, T found )
	{
		if ( found is null )
			Report( function );
		else
			list.Add( found );
	}

	private void Report( DmxElement function )
	{
		World.ReportMissing( function.GetText( "functionName" ) );
	}

	private bool IsKnownEmitter( DmxElement emitter )
	{
		if ( emitter.GetText( "functionName" ).ToLowerInvariant() is "emit_continuously" or "emit_instantaneously" or "emit noise" )
			return true;

		Report( emitter );
		return false;
	}

	// gives a place to this and what belongs to it
	public void SetPoint( int number, in ParticlePoint point )
	{
		if ( number is < 0 or >= MAX_POINTS )
			return;

		HighestPoint = Math.Max( HighestPoint, number );

		if ( !is_own[number] )
			points[number] = point with { Previous = Time == 0 ? point.Position : points[number].Position };

		foreach ( var child in Children )
		{
			child.SetPoint( number, point );
		}
	}

	// puts one of its points somewhere by itself, whatever it is given later
	public void SetOwnPoint( int number, Vector position )
	{
		if ( number is < 0 or >= MAX_POINTS )
			return;

		HighestPoint = Math.Max( HighestPoint, number );
		points[number] = new ParticlePoint { Position = position, Angles = points[number].Angles, Previous = is_own[number] ? points[number].Position : position };
		is_own[number] = true;

		foreach ( var child in Children )
		{
			child.SetOwnPoint( number, position );
		}
	}

	public ref readonly ParticlePoint GetPoint( int number )
	{
		return ref points[Math.Clamp( number, 0, MAX_POINTS - 1 )];
	}

	// makes no more particles, and takes away what there is if that should happen at once
	public void Stop( bool at_once )
	{
		is_stopped = true;

		if ( at_once )
			Particles.Clear();

		foreach ( var child in Children )
		{
			child.Stop( at_once );
		}
	}

	// lets time pass
	public void Update( float seconds )
	{
		traces = 0;

		for ( var i = 0; i < MAX_STEPS && seconds > SHORTEST_STEP; i++ )
		{
			var step = Math.Min( seconds, longest );
			seconds -= step;
			Step( step );
		}
	}

	// remembers its points as where they were, so that nothing follows them twice
	private void Rest()
	{
		for ( var i = 0; i <= HighestPoint; i++ )
		{
			points[i].Previous = points[i].Position;
		}
	}

	private void Step( float seconds )
	{
		if ( delay > 0 )
		{
			delay -= seconds;
			return;
		}

		if ( Time == 0 )
			Emit( Definition.Values.GetInt( "initial_particles" ) );

		foreach ( var emitter in emitters )
		{
			Emit( Count( emitter, seconds ) );
		}

		Time += seconds;

		foreach ( var (values, change) in operators )
		{
			if ( ParticleOperators.GetStrength( values, Time ) is > 0 and var strength )
				change( this, seconds, strength );
		}

		Particles.RemoveAll( particle => particle.IsDead || !float.IsFinite( particle.Position.LengthSquared() ) );
		LastStep = seconds;

		foreach ( var child in Children )
		{
			child.Step( seconds );
		}

		Rest();
	}

	// returns how many particles an emitter makes in a step
	private int Count( Emitter emitter, float seconds )
	{
		var values = emitter.Values;
		var start = values.GetFloat( "emission_start_time" );

		if ( is_stopped || emitter.IsDone || Time + seconds < start )
			return 0;

		var scale = GetEmissionScale( values );

		if ( values.GetText( "functionName" ).Equals( "emit_instantaneously", StringComparison.OrdinalIgnoreCase ) )
		{
			var (least, most) = (values.GetInt( "num_to_emit_minimum", -1 ), values.GetInt( "num_to_emit", 100 ));
			emitter.IsDone = true;
			return (int)((least < 0 ? most : (int)GetRandom( least, most + 1 )) * scale);
		}

		var duration = values.GetFloat( "emission_duration" );
		emitter.IsDone = duration > 0 && Time >= start + duration;

		if ( emitter.IsDone )
			return 0;

		var rate = values.GetFloat( "emission_rate", 100 );

		if ( values.Values.ContainsKey( "emission_maximum" ) )
			rate = ParticleMath.Remap( ParticleMath.GetNoise( new Vector( Time * values.GetFloat( "time noise coordinate scale", 0.1f ) ) ), -1, 1, values.GetFloat( "emission_minimum" ), values.GetFloat( "emission_maximum" ) );

		emitter.Owed = Math.Min( emitter.Owed + rate * scale * seconds, MAX_PARTICLES );
		var count = (int)emitter.Owed;
		emitter.Owed -= count;
		return Math.Max( 0, count );
	}

	private float GetEmissionScale( DmxElement values )
	{
		var scale = 1f;

		if ( values.GetInt( "emission count scale control point", -1 ) is >= 0 and var number )
		{
			var position = GetPoint( number ).Position;
			scale = values.GetInt( "emission count scale control point field" ) switch { 1 => position.Y, 2 => position.Z, _ => position.X };
		}

		if ( values.GetFloat( "scale emission to used control points" ) is > 0 and var share )
			scale *= 1 + (HighestPoint - 1) * share;

		if ( values.GetBool( "use parent particles for emission scaling" ) && Parent is not null )
			scale *= Parent.Particles.Count;

		return Math.Clamp( scale, 0, MAX_PARTICLES );
	}

	private void Emit( int count )
	{
		var values = Definition.Values;
		var colour = values.GetColour( "color" );

		for ( var i = 0; i < count && Particles.Count < limit; i++ )
		{
			var particle = new FileParticle
			{
				Id = next_id++,
				Created = Time,
				Position = points[0].Position,
				Previous = points[0].Position,
				Radius = values.GetFloat( "radius", 5 ),
				Rotation = SourceMath.ToRadians( values.GetFloat( "rotation" ) ),
				RotationSpeed = SourceMath.ToRadians( values.GetFloat( "rotation_speed" ) ),
				Colour = colour.Colour,
				Alpha = colour.Alpha,
				Sequence = values.GetInt( "sequence_number" ),
				SecondSequence = values.GetInt( "sequence_number 1" )
			};

			foreach ( var initializer in initializers )
			{
				initializer( this, particle );
			}

			particle.Begin();
			Particles.Add( particle );
		}
	}

	public float GetAge( FileParticle particle )
	{
		return Time - particle.Created;
	}

	// returns true if there may be another trace in this update
	public bool TryTrace()
	{
		return traces++ < MAX_TRACES;
	}

	// returns the light at a point as a colour that others are multiplied by
	public Vector GetLight( Vector point )
	{
		return Vector.Clamp( World.GetLight( point ), Vector.Zero, Vector.One );
	}

	public float GetRandom()
	{
		return random.NextSingle();
	}

	public float GetRandom( float low, float high, float exponent = 1 )
	{
		return low + (high - low) * (exponent == 1 ? GetRandom() : MathF.Pow( GetRandom(), exponent ));
	}

	public Vector GetRandom( Vector low, Vector high )
	{
		return low + (high - low) * new Vector( GetRandom(), GetRandom(), GetRandom() );
	}

	// returns a random direction, and how far along it a place spread evenly in a ball of size 1 is
	public Vector GetWay( out float length )
	{
		var height = GetRandom( -1, 1 );
		var (sin, cos) = MathF.SinCos( GetRandom( 0, MathF.Tau ) );
		var width = MathF.Sqrt( 1 - height * height );
		length = MathF.Cbrt( GetRandom() );
		return new Vector( cos * width, sin * width, height );
	}
}
