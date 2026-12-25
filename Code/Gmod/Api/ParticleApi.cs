using System;
using Vector = System.Numerics.Vector3;

// one flat piece of smoke, spark or the like that flies on by itself
public sealed class LuaParticle : LuaUserdata
{
	public override string Kind => "CLuaParticle";

	public LuaMaterial Material { get; set; }
	public Vector Position { get; set; }
	public Vector Velocity { get; set; }
	public Vector Gravity { get; set; }
	public Vector Angles { get; set; }
	public Vector Turning { get; set; }
	public Paint Colour { get; set; } = new( 255, 255, 255 );
	public float Age { get; set; }
	public float DieTime { get; set; }
	public float StartAlpha { get; set; } = 255;
	public float EndAlpha { get; set; }
	public float StartSize { get; set; }
	public float EndSize { get; set; }
	public float StartLength { get; set; }
	public float EndLength { get; set; }

	// true if it is longer the faster it flies
	public bool IsStretched { get; set; }
	public float Roll { get; set; }
	public float RollSpeed { get; set; }
	public float AirResistance { get; set; }
	public float Bounce { get; set; }
	public bool Collides { get; set; }
	public LuaValue OnCollide { get; set; }
	public LuaValue OnThink { get; set; }
	public double? NextThink { get; set; }

	public bool IsDead => Age >= DieTime;

	// returns something between its values at the start and end, for how old the particle is now
	public float Mix( float start, float end )
	{
		return DieTime <= 0 ? end : start + (end - start) * Math.Clamp( Age / DieTime, 0, 1 );
	}
}

// what makes particles and holds those that still fly
public sealed class LuaEmitter : LuaUserdata
{
	public override string Kind => "CLuaEmitter";

	public Vector Position { get; set; }
	public bool IsFlat { get; init; }
	public bool IsFinished { get; set; }
	public bool IsHidden { get; set; }

	// how far from the eyes particles start and stop fading out
	public (float From, float To) NearClip { get; set; }
	public List<LuaParticle> Particles { get; } = new();
}

// gmod's particles that scripts make one by one
public sealed class ParticleApi
{
	private const int EMITTER_ID = 24;
	private const int PARTICLE_ID = 23;
	private const int MAX_PARTICLES = 8192;
	private const uint MASK_WORLD = 0x1400B;
	private const float SURFACE_GAP = 0.1f;
	private const float RESISTANCE_SCALE = 0.01f;

	private readonly ClientLua lua;
	private readonly List<LuaEmitter> emitters = new();
	private readonly List<StageCorner> corners = new();
	private int count;

	public ParticleApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		api.AddClass( "CLuaEmitter", EMITTER_ID );
		api.AddClass( "CLuaParticle", PARTICLE_ID );
		api.Add( "Global.ParticleEmitter", call =>
		{
			var emitter = new LuaEmitter { Meta = api.GetClass( "CLuaEmitter" ), Position = call.Vector( 1 ), IsFlat = call[2].IsTrue };
			emitters.Add( emitter );
			return call.Return( emitter );
		} );
		AddEmitters( api );
		AddParticles( api );
	}

	private void AddEmitters( LuaApi api )
	{
		LuaEmitter Get( LuaCall call )
		{
			return call.Object<LuaEmitter>( 1, "CLuaEmitter" );
		}

		void Set( string name, Action<LuaCall, LuaEmitter> set )
		{
			api.Add( $"CLuaEmitter:{name}", call =>
			{
				set( call, Get( call ) );
				return call.Return();
			} );
		}

		api.Add( "CLuaEmitter:Add", call =>
		{
			var emitter = Get( call );

			if ( count >= MAX_PARTICLES )
				return call.Return();

			var particle = new LuaParticle { Meta = api.GetClass( "CLuaParticle" ), Material = ReadMaterial( call, 2 ), Position = call.Vector( 3 ) };
			emitter.Particles.Add( particle );
			count++;

			// one that was finished too early still shows what is put in it
			if ( !emitters.Contains( emitter ) )
				emitters.Add( emitter );

			return call.Return( particle );
		} );
		api.Add( "CLuaEmitter:GetNumActiveParticles", call => call.Return( Get( call ).Particles.Count ) );
		api.Add( "CLuaEmitter:GetPos", call => call.Return( VectorApi.Make( api, Get( call ).Position ) ) );
		api.Add( "CLuaEmitter:Is3D", call => call.Return( Get( call ).IsFlat ) );
		api.Add( "CLuaEmitter:IsValid", call => call.Return( !Get( call ).IsFinished ) );
		Set( "Finish", ( _, emitter ) => emitter.IsFinished = true );
		Set( "SetPos", ( call, emitter ) => emitter.Position = call.Vector( 2 ) );
		Set( "SetNoDraw", ( call, emitter ) => emitter.IsHidden = call[2].IsTrue );
		Set( "SetNearClip", ( call, emitter ) => emitter.NearClip = ((float)call.Number( 2 ), (float)call.Number( 3 )) );
		Set( "Draw", ( _, emitter ) => Draw( emitter ) );

		// everything is drawn wherever it is, so there is nothing to tell about how far it reaches
		Set( "SetBBox", ( _, _ ) => { } );
		Set( "SetParticleCullRadius", ( _, _ ) => { } );
	}

	private void AddParticles( LuaApi api )
	{
		LuaParticle Get( LuaCall call )
		{
			return call.Object<LuaParticle>( 1, "CLuaParticle" );
		}

		void Set( string name, Action<LuaCall, LuaParticle> set )
		{
			api.Add( $"CLuaParticle:{name}", call =>
			{
				set( call, Get( call ) );
				return call.Return();
			} );
		}

		void AddNumber( string name, Func<LuaParticle, float> get, Action<LuaParticle, float> set )
		{
			api.Add( $"CLuaParticle:Get{name}", call => call.Return( get( Get( call ) ) ) );
			Set( $"Set{name}", ( call, particle ) => set( particle, (float)call.Number( 2 ) ) );
		}

		void AddVector( string name, Func<LuaParticle, Vector> get, Action<LuaParticle, Vector> set )
		{
			api.Add( $"CLuaParticle:Get{name}", call => call.Return( VectorApi.Make( api, get( Get( call ) ) ) ) );
			Set( $"Set{name}", ( call, particle ) => set( particle, call.Vector( 2 ) ) );
		}

		void AddAngle( string name, Func<LuaParticle, Vector> get, Action<LuaParticle, Vector> set )
		{
			api.Add( $"CLuaParticle:Get{name}", call => call.Return( AngleApi.Make( api, get( Get( call ) ) ) ) );
			Set( $"Set{name}", ( call, particle ) => set( particle, call.Angle( 2 ) ) );
		}

		AddNumber( "DieTime", particle => particle.DieTime, ( particle, value ) => particle.DieTime = value );
		AddNumber( "LifeTime", particle => particle.Age, ( particle, value ) => particle.Age = value );
		AddNumber( "StartAlpha", particle => particle.StartAlpha, ( particle, value ) => particle.StartAlpha = value );
		AddNumber( "EndAlpha", particle => particle.EndAlpha, ( particle, value ) => particle.EndAlpha = value );
		AddNumber( "StartSize", particle => particle.StartSize, ( particle, value ) => particle.StartSize = value );
		AddNumber( "EndSize", particle => particle.EndSize, ( particle, value ) => particle.EndSize = value );
		AddNumber( "StartLength", particle => particle.StartLength, ( particle, value ) => particle.StartLength = value );
		AddNumber( "EndLength", particle => particle.EndLength, ( particle, value ) => particle.EndLength = value );
		Set( "SetVelocityScale", ( call, particle ) => particle.IsStretched = call[2].IsTrue );
		AddNumber( "Roll", particle => particle.Roll, ( particle, value ) => particle.Roll = value );
		AddNumber( "RollDelta", particle => particle.RollSpeed, ( particle, value ) => particle.RollSpeed = value );
		AddNumber( "AirResistance", particle => particle.AirResistance, ( particle, value ) => particle.AirResistance = value );
		AddNumber( "Bounce", particle => particle.Bounce, ( particle, value ) => particle.Bounce = value );
		AddVector( "Pos", particle => particle.Position, ( particle, value ) => particle.Position = value );
		AddVector( "Velocity", particle => particle.Velocity, ( particle, value ) => particle.Velocity = value );
		AddVector( "Gravity", particle => particle.Gravity, ( particle, value ) => particle.Gravity = value );
		AddAngle( "Angles", particle => particle.Angles, ( particle, value ) => particle.Angles = value );
		AddAngle( "AngleVelocity", particle => particle.Turning, ( particle, value ) => particle.Turning = value );

		api.Add( "CLuaParticle:GetColor", call => call.Return( Get( call ).Colour.Red, Get( call ).Colour.Green, Get( call ).Colour.Blue ) );
		Set( "SetColor", ( call, particle ) => particle.Colour = new Paint( ReadByte( call, 2 ), ReadByte( call, 3 ), ReadByte( call, 4 ) ) );
		api.Add( "CLuaParticle:GetMaterial", call => call.Return( Get( call ).Material ) );
		Set( "SetMaterial", ( call, particle ) => particle.Material = ReadMaterial( call, 2 ) );
		Set( "SetCollide", ( call, particle ) => particle.Collides = call[2].IsTrue );
		Set( "SetCollideCallback", ( call, particle ) => particle.OnCollide = call[2] );
		Set( "SetThinkFunction", ( call, particle ) => particle.OnThink = call[2] );
		Set( "SetNextThink", ( call, particle ) => particle.NextThink = call.Number( 2 ) );

		// everything lua draws is evenly lit
		Set( "SetLighting", ( _, _ ) => { } );
	}

	// moves every particle on
	public void Think()
	{
		var seconds = (float)lua.FrameTime;

		foreach ( var emitter in emitters.ToList() )
		{
			foreach ( var particle in emitter.Particles.ToList() )
			{
				Move( particle, seconds );
			}

			count -= emitter.Particles.RemoveAll( particle => particle.IsDead );
		}

		emitters.RemoveAll( emitter => emitter.IsFinished && emitter.Particles.Count == 0 );
	}

	// draws every emitter that is not drawn by the script that has it
	public void Draw()
	{
		foreach ( var emitter in emitters.Where( emitter => !emitter.IsHidden ).ToList() )
		{
			Draw( emitter );
		}
	}

	private void Move( LuaParticle particle, float seconds )
	{
		particle.Age += seconds;
		particle.Velocity += particle.Gravity * seconds;
		particle.Velocity *= Math.Max( 0, 1 - particle.AirResistance * RESISTANCE_SCALE * seconds );
		particle.Roll += particle.RollSpeed * seconds;
		particle.Angles += particle.Turning * seconds;
		var next = particle.Position + particle.Velocity * seconds;

		if ( particle.Collides && particle.Velocity != Vector.Zero && lua.World.Trace( new TraceQuery( particle.Position, next, Vector.Zero, Vector.Zero, MASK_WORLD, false, _ => false ) ) is { IsHit: true } hit )
			next = Collide( particle, next, hit );

		particle.Position = next;

		if ( particle.NextThink is not { } time || time > lua.Time || particle.OnThink.IsNil )
			return;

		particle.NextThink = null;
		lua.Call( particle.OnThink, particle );
	}

	// returns where a particle that ran into something ends up
	private Vector Collide( LuaParticle particle, Vector next, in TraceHit hit )
	{
		var place = Vector.Lerp( particle.Position, next, hit.Fraction ) + hit.Normal * SURFACE_GAP;
		particle.Position = place;
		particle.Velocity = Vector.Reflect( particle.Velocity, hit.Normal ) * particle.Bounce;

		if ( !particle.OnCollide.IsNil )
			lua.Call( particle.OnCollide, particle, VectorApi.Make( lua.Api, place ), VectorApi.Make( lua.Api, hit.Normal ) );

		return particle.Position;
	}

	private void Draw( LuaEmitter emitter )
	{
		foreach ( var group in emitter.Particles.GroupBy( particle => particle.Material ) )
		{
			corners.Clear();

			foreach ( var particle in group )
			{
				AddParticle( emitter, particle );
			}

			lua.Stage.DrawTriangles( group.Key, corners );
		}
	}

	private void AddParticle( LuaEmitter emitter, LuaParticle particle )
	{
		var alpha = particle.Mix( particle.StartAlpha, particle.EndAlpha ) * GetNearness( emitter, particle );

		if ( alpha <= 0 )
			return;

		var size = particle.Mix( particle.StartSize, particle.EndSize );
		var length = particle.Mix( particle.StartLength, particle.EndLength );

		if ( particle.IsStretched )
			length *= particle.Velocity.Length();

		var colour = particle.Colour with { Alpha = (byte)Math.Clamp( alpha, 0, 255 ) };
		var middle = particle.Position;
		Vector across, down;

		if ( length > 0 && particle.Velocity != Vector.Zero )
		{
			// a streak trails behind the way it flies
			var along = SourceMath.Normalize( particle.Velocity ) * length;
			across = SourceMath.Normalize( Vector.Cross( along, lua.Stage.Camera.Position - middle ) ) * size;
			down = along / 2;
			middle -= down;
		}
		else
		{
			var (_, left, up) = SourceMath.GetAxes( emitter.IsFlat ? particle.Angles : lua.Stage.Camera.Angles );
			var (sin, cos) = MathF.SinCos( particle.Roll );
			across = (-left * cos + up * sin) * size;
			down = (-up * cos - left * sin) * size;
		}

		var a = new StageCorner( middle - across - down, 0, 0, colour );
		var b = new StageCorner( middle + across - down, 1, 0, colour );
		var c = new StageCorner( middle + across + down, 1, 1, colour );
		var d = new StageCorner( middle - across + down, 0, 1, colour );
		corners.AddRange( [a, b, c, a, c, d] );
	}

	// returns how much of a particle is left to see for how near the eyes it is
	private float GetNearness( LuaEmitter emitter, LuaParticle particle )
	{
		var (from, to) = emitter.NearClip;

		if ( to <= from )
			return 1;

		return Math.Clamp( (Vector.Distance( particle.Position, lua.Stage.Camera.Position ) - from) / (to - from), 0, 1 );
	}

	private LuaMaterial ReadMaterial( LuaCall call, int index )
	{
		return call[index].Reference as LuaMaterial ?? lua.Materials.Find( call.String( index ) );
	}

	private static byte ReadByte( LuaCall call, int index )
	{
		return (byte)Math.Clamp( call.Number( index ), 0, 255 );
	}
}
