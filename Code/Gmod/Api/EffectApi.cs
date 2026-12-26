using System;
using Vector = System.Numerics.Vector3;

// something short to see, by the name gmod has for it: where it is, and what about it lua chose
public readonly record struct EffectRequest( string Name, Vector Origin )
{
	public Vector Start { get; init; }
	public Vector Normal { get; init; }
	public Vector Angles { get; init; }
	public LuaEntity Entity { get; init; }
	public int Attachment { get; init; }
	public double Scale { get; init; } = 1;
	public double Magnitude { get; init; }
	public double Radius { get; init; }
	public int Flags { get; init; }
	public int Colour { get; init; }
	public int SurfaceProperty { get; init; }
	public int DamageType { get; init; }
	public int HitBox { get; init; }
}

// shows effects, which are either scripts or what the game has for gmod's own
public sealed class EffectApi
{
	public const string CLASS = "class CLuaEffect";
	public const string BUBBLES = "Bubbles";
	public const string BUBBLE_TRAIL = "BubbleTrail";
	private const int MAX_EFFECTS = 2048;
	private const string TRACER = "Tracer";
	private const string NEAR_MISS_SOUND = "Bullets.DefaultNearmiss";
	private const float NEAR_MISS = 144;
	private const double MISS_PAUSE = 0.1;

	private readonly ClientLua lua;
	private readonly List<LuaEntity> running = new();
	private readonly List<(double Time, EffectRequest Request)> later = new();
	private double last_miss = double.MinValue;

	public EffectApi( ClientLua lua )
	{
		this.lua = lua;
		lua.Api.Add( "util.Effect", call =>
		{
			var name = call.String( 1 );
			Play( name, Read( name, call.Object<LuaRecord>( 2, "CEffectData" ) ) );
			return call.Return();
		} );

		lua.Api.Add( "effects.TracerSound", call =>
		{
			var (start, end) = (call.Vector( 1 ), call.Vector( 2 ));
			var ears = lua.World.Eyes.Position;
			var way = end - start;
			var nearest = start + way * Math.Clamp( Vector.Dot( ears - start, way ) / MathF.Max( way.LengthSquared(), 1 ), 0, 1 );

			if ( Vector.Distance( ears, nearest ) < NEAR_MISS && lua.Time - last_miss > MISS_PAUSE )
			{
				last_miss = lua.Time;
				lua.Sounds.Play( new SoundRequest( call.String( 4, NEAR_MISS_SOUND ) ) { Position = nearest } );
			}

			return call.Return();
		} );

		// these fill a box or follow a line, rise by some height and drift
		foreach ( var name in new[] { BUBBLES, BUBBLE_TRAIL } )
		{
			lua.Api.Add( $"effects.{name}", call =>
			{
				var request = new EffectRequest( name, call.Vector( 2 ) ) { Start = call.Vector( 1 ), Magnitude = call.Number( 3 ), Radius = call.Number( 4 ), Scale = call.Number( 5, 0 ) };

				if ( later.Count < MAX_EFFECTS )
					later.Add( (lua.Time + call.Number( 6, 0 ), request) );

				return call.Return();
			} );
		}

		// these start at the weapon of who shoots if that is known
		foreach ( var name in new[] { "util.ParticleTracer", "util.ParticleTracerEx" } )
		{
			lua.Api.Add( name, call =>
			{
				lua.World.ShowEffect( new EffectRequest( TRACER, call.Vector( 3 ) ) { Start = call.Vector( 2 ), Entity = call[5].IsNil ? null : lua.Entities.FindIndex( call.Integer( 5 ) ), Attachment = call.Integer( 6, 0 ) } );
				return call.Return();
			} );
		}
	}

	// starts an effect by its name
	public void Play( string name, in EffectRequest request )
	{
		if ( running.Count >= MAX_EFFECTS )
			return;

		if ( lua.CallLibrary( "effects", "Create", name ).Table is not { } script )
		{
			if ( EngineParticles.Find( request ) is { } system && lua.ParticleSystems.TryShow( system, false ) )
				return;

			lua.World.ShowEffect( request );
			return;
		}

		var effect = lua.Entities.Create( CLASS );
		effect.Position = request.Origin;
		effect.Table = script;
		script["Entity"] = effect;
		running.Add( effect );
		lua.Entities.CallScript( effect, "Init", Write( request ) );
	}

	// moves scripted effects on and removes those that are done
	public void Think()
	{
		foreach ( var effect in running.ToList() )
		{
			if ( effect.IsValid && !lua.Entities.CallScript( effect, "Think" ).IsTrue )
				lua.Entities.Remove( effect );
		}

		running.RemoveAll( effect => !effect.IsValid );

		foreach ( var (_, request) in later.Where( entry => entry.Time <= lua.Time ).ToList() )
		{
			lua.World.ShowEffect( request );
		}

		later.RemoveAll( entry => entry.Time <= lua.Time );
	}

	// draws scripted effects
	public void Draw()
	{
		foreach ( var effect in running.Where( effect => effect.IsValid && !effect.IsHidden ).ToList() )
		{
			lua.Entities.CallScript( effect, "Render" );
		}
	}

	private static EffectRequest Read( string name, LuaRecord data )
	{
		return new EffectRequest( name, data.GetVector( "Origin" ) )
		{
			Start = data.GetVector( "Start" ),
			Normal = data.GetVector( "Normal" ),
			Angles = data.GetVector( "Angles" ),
			Entity = data.Values.GetValueOrDefault( "Entity" ).Reference as LuaEntity,
			Attachment = (int)data.GetNumber( "Attachment" ),
			Scale = data.Values.TryGetValue( "Scale", out var scale ) ? scale.Number : 1,
			Magnitude = data.GetNumber( "Magnitude" ),
			Radius = data.GetNumber( "Radius" ),
			Flags = (int)data.GetNumber( "Flags" ),
			Colour = (int)data.GetNumber( "Color" ),
			SurfaceProperty = (int)data.GetNumber( "SurfaceProp" ),
			DamageType = (int)data.GetNumber( "DamageType" ),
			HitBox = (int)data.GetNumber( "HitBox" )
		};
	}

	private LuaRecord Write( in EffectRequest request )
	{
		var data = RecordApi.Make( lua, "CEffectData" );
		data.Values["Origin"] = VectorApi.Make( lua.Api, request.Origin );
		data.Values["Start"] = VectorApi.Make( lua.Api, request.Start );
		data.Values["Normal"] = VectorApi.Make( lua.Api, request.Normal );
		data.Values["Angles"] = AngleApi.Make( lua.Api, request.Angles );
		data.Values["Entity"] = request.Entity ?? lua.Entities.Null;
		data.Values["Attachment"] = request.Attachment;
		data.Values["Scale"] = request.Scale;
		data.Values["Magnitude"] = request.Magnitude;
		data.Values["Radius"] = request.Radius;
		data.Values["Flags"] = request.Flags;
		data.Values["Color"] = request.Colour;
		data.Values["SurfaceProp"] = request.SurfaceProperty;
		data.Values["DamageType"] = request.DamageType;
		data.Values["HitBox"] = request.HitBox;
		return data;
	}
}
