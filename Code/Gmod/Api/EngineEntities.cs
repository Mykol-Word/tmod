using System;
using Vector = System.Numerics.Vector3;

// shows the server's entities that are not models: lights, beams, sprites, fire and smoke
public sealed class EngineEntities
{
	private const float FLAME_SIZE = 30;
	private const float SMOKE_SIZE = 100;
	private const float FIRE_HEIGHT = 256;
	private const float FIRE_SIZE = 64;
	private const float MIN_SCALE = 0.3f;
	private const float MAX_SCALE = 4;
	private const int MAX_POINTS = 63;
	private const string FIRE = "fire";
	private const string SMOKE = "smoke";

	private readonly ClientLua lua;
	private readonly Dictionary<string, Action<IStage, LuaEntity>> kinds;
	private readonly Dictionary<LuaEntity, (string Name, IGameParticles Shown)> particles = new();
	private readonly HashSet<LuaEntity> used = new();

	// the entities that are shown here, out of those there were when they were last looked for
	private readonly List<(Entity Source, Action<IStage, LuaEntity> Show)> shown = new();
	private IReadOnlyList<Entity> searched;

	public EngineEntities( ClientLua lua )
	{
		this.lua = lua;
		kinds = new()
		{
			["CEnvProjectedTexture"] = lua.Lights.DrawProjector,
			["CDynamicLight"] = lua.Lights.DrawLamp,
			["CBeam"] = ( _, entity ) => lua.Beams.DrawBeam( entity ),
			["CSprite"] = ( _, entity ) => lua.Beams.DrawSprite( entity ),
			["CSpriteOriented"] = ( _, entity ) => lua.Beams.DrawSprite( entity ),
			["CSpriteTrail"] = ( _, entity ) => lua.Beams.DrawTrail( entity ),
			["CEntityFlame"] = ( _, entity ) => ShowFlame( entity ),
			["CFireSmoke"] = ( _, entity ) => ShowFire( entity ),
			["CFireTrail"] = ( _, entity ) => Show( entity, FIRE, lua.GetPlace( entity ), 1 ),
			["CSteamJet"] = ( _, entity ) => ShowSmoke( entity ),
			["CSmokeStack"] = ( _, entity ) => ShowSmoke( entity ),
			["SmokeTrail"] = ( _, entity ) => ShowSmoke( entity ),
			["RocketTrail"] = ( _, entity ) => ShowSmoke( entity ),
			["DustTrail"] = ( _, entity ) => ShowSmoke( entity ),
			["CParticleSystem"] = ( _, entity ) => ShowSystem( entity )
		};
	}

	// shows all of them in this frame
	public void Draw( IStage stage )
	{
		used.Clear();

		if ( searched != lua.Client.Entities.All )
		{
			searched = lua.Client.Entities.All;
			shown.Clear();

			foreach ( var source in searched )
			{
				if ( kinds.TryGetValue( source.Class.Name, out var show ) )
					shown.Add( (source, show) );
			}
		}

		foreach ( var (source, show) in shown )
		{
			if ( !source.IsVisible )
				continue;

			var entity = lua.Entities.Find( source );

			if ( !entity.IsHidden && ((int)EntityApi.GetNumber( entity, "m_fEffects" ) & WorldPainter.HIDDEN) == 0 )
				show( stage, entity );
		}

		foreach ( var (entity, (_, old)) in particles.Where( pair => !used.Contains( pair.Key ) ).ToList() )
		{
			old?.Stop( false );
			particles.Remove( entity );
		}
	}

	private void ShowFlame( LuaEntity flame )
	{
		if ( lua.Entities.FindHandle( flame.Source.GetInt( "m_hEntAttached" ) ) is not { IsValid: true } burning )
			return;

		// what is seen from inside would hide everything
		if ( burning == lua.LocalPlayer && !lua.World.IsPlayerShown )
			return;

		var (mins, maxs) = EntityApi.GetBounds( lua, burning );
		var place = lua.GetPlace( burning );

		if ( lua.ParticleSystems.Library.Find( EngineParticles.BURNING ) is null )
		{
			Show( flame, FIRE, place, (maxs - mins).Length() / FLAME_SIZE );
			return;
		}

		Show( flame, EngineParticles.BURNING, place, 1 );
		particles[flame].Shown?.SetPoint( 0, place.Position, place.Angles, (mins, maxs) );
		particles[flame].Shown?.SetPoint( 1, place.Position, place.Angles, (mins, maxs) );
	}

	private void ShowFire( LuaEntity fire )
	{
		var name = EngineParticles.FindFire( fire.Source.GetFloat( "m_flStartScale" ), fire.Source.GetInt( "m_nFlags" ) );

		if ( lua.ParticleSystems.Library.Find( name ) is not null )
			Show( fire, name, lua.GetPlace( fire ), 1 );
		else
			Show( fire, FIRE, lua.GetPlace( fire ), fire.Source.GetFloat( "m_flScale" ) * FIRE_HEIGHT / FIRE_SIZE );
	}

	private void ShowSmoke( LuaEntity entity )
	{
		if ( entity.Source.GetInt( "m_bEmit" ) != 0 )
			Show( entity, SMOKE, lua.GetPlace( entity ), entity.Source.GetFloat( "m_EndSize" ) / SMOKE_SIZE );
	}

	private void ShowSystem( LuaEntity entity )
	{
		if ( entity.Source.GetInt( "m_bActive" ) != 0 && lua.Client.GetParticleName( entity.Source.GetInt( "m_iEffectIndex" ) ) is { Length: > 0 } name )
		{
			Show( entity, name, lua.GetPlace( entity ), 1 );

			for ( var i = 0; i < MAX_POINTS && EntityApi.GetHandle( lua, entity, $"m_hControlPointEnts.{i:000}" ) is { IsValid: true } target; i++ )
			{
				var (position, angles) = lua.GetPlace( target );
				particles[entity].Shown?.SetPoint( i + 1, position, angles, EntityApi.GetBounds( lua, target ) );
			}
		}
	}

	// keeps something going at a place for as long as this is called every frame
	private void Show( LuaEntity entity, string name, (Vector Position, Vector Angles) place, float scale )
	{
		used.Add( entity );

		if ( !particles.TryGetValue( entity, out var known ) || known.Name != name )
		{
			known.Shown?.Stop( false );
			particles[entity] = known = (name, lua.ParticleSystems.Begin( name ));

			// what is over at once is not started again
			if ( known.Shown is null )
				lua.World.ShowEffect( new EffectRequest( name, place.Position ) { Start = place.Position, Angles = place.Angles, Normal = SourceMath.GetAxes( place.Angles ).Forward } );
		}

		known.Shown?.Place( place.Position, place.Angles, Math.Clamp( scale, MIN_SCALE, MAX_SCALE ) );
	}
}
