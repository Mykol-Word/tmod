using System;
using Vector = System.Numerics.Vector3;

// one of gmod's named particle systems while it runs, which can be on an entity
public sealed class LuaParticleSystem : LuaUserdata
{
	public string Name { get; init; } = "";
	public LuaEntity Owner { get; init; }
	public int Attachment { get; init; }
	public bool Follows { get; init; }

	// where it is, or where on what it follows
	public Vector Offset { get; set; }
	public Vector Angles { get; set; }

	// places a script gave it by their number, where the first is where it is
	public Dictionary<int, Vector> Points { get; } = new();
	public Dictionary<int, LuaEntity> PointOwners { get; } = new();

	// what is shown for it, or null if that was over at once
	public IGameParticles Shown { get; set; }
	public bool IsStopped { get; set; }
	public bool IsInView { get; set; }

	// when what stands in for something that is over quickly ends, or null if it goes on
	public double? End { get; set; }
	public bool IsSimulated { get; set; } = true;

	public bool IsRunning => Shown is { IsRunning: true };

	public override string Kind => "CNewParticleEffect";
}

// gmod's particle systems that are started by name
public sealed class ParticleSystemApi
{
	private const string CLASS = "CNewParticleEffect";
	private const int ID = 40;
	private const int FOLLOW = 1;
	private const int CUSTOM = 2;
	private const int POINT = 3;
	private const int POINT_FOLLOW = 4;
	private const int WORLD = 5;
	private const int MAX_SYSTEMS = 512;
	private const float AXIS_SIZE = 100;

	// how long something that only resembles a system goes on, and how close another has to start to carry it on
	private const float STAND_IN_SECONDS = 0.5f;
	private const float SAME_PLACE = 32;

	private readonly ClientLua lua;
	private readonly List<LuaParticleSystem> running = new();
	private readonly List<FileParticles> shown = new();

	// what the systems of addons and maps are like
	public ParticleLibrary Library { get; }

	public ParticleSystemApi( ClientLua lua )
	{
		this.lua = lua;
		Library = new ParticleLibrary( lua );
		var api = lua.Api;
		api.AddClass( CLASS, ID );
		api.Add( "Global.PrecacheParticleSystem", call => call.Return() );
		api.Add( "Global.ParticleEffect", call =>
		{
			var parent = call[4].Reference is LuaEntity { IsValid: true } entity ? entity : null;
			var (position, angles) = (call.Vector( 2 ), call.Angle( 3 ));

			if ( parent is not null )
			{
				var (origin, turn) = lua.GetPlace( parent );
				(position, angles) = (SourceMath.Unrotate( position - origin, turn ), SourceMath.Separate( turn, angles ));
			}

			StartOnce( new LuaParticleSystem { Name = call.String( 1 ), Owner = parent, Follows = parent is not null, Offset = position, Angles = angles } );
			return call.Return();
		} );
		api.Add( "Global.ParticleEffectAttach", call =>
		{
			Start( Attach( call.String( 1 ), call.Integer( 2 ), call[3].Reference as LuaEntity, call.Integer( 4, 0 ), Vector.Zero ) );
			return call.Return();
		} );
		api.Add( "Global.CreateParticleSystem", call => call.Return( Start( Attach( call.String( 2 ), call.Integer( 3 ), call.Entity( 1 ), call.Integer( 4, 0 ), call[5].IsNil ? Vector.Zero : call.Vector( 5 ) ) ) ) );
		api.Add( "Global.CreateParticleSystemNoEntity", call => call.Return( Start( new LuaParticleSystem { Name = call.String( 1 ), Offset = call.Vector( 2 ), Angles = call[3].IsNil ? Vector.Zero : call.Angle( 3 ) } ) ) );
		api.Add( "Entity:CreateParticleEffect", call =>
		{
			var system = Attach( call.String( 2 ), call.Integer( 3, 0 ) > 0 ? POINT_FOLLOW : FOLLOW, call.Entity( 1 ), call.Integer( 3, 0 ), Vector.Zero );

			for ( var i = 1; call[4].Table?[i].Table is { } point; i++ )
			{
				if ( point["entity"].Reference is LuaEntity { IsValid: true } entity )
					system.PointOwners[i] = entity;

				if ( point["position"].Reference is LuaVector position )
					system.Points[i] = position.Value;
			}

			return call.Return( Start( system ) );
		} );

		// adds a function that ends what is on an entity
		void AddStop( string name, bool at_once, Func<LuaCall, LuaParticleSystem, bool> fits )
		{
			api.Add( $"Entity:{name}", call =>
			{
				var entity = call.Entity( 1 );

				foreach ( var system in running.Where( system => system.Owner == entity && fits( call, system ) ).ToList() )
				{
					Stop( system, at_once );
				}

				return call.Return();
			} );
		}

		AddStop( "StopParticles", true, ( _, _ ) => true );
		AddStop( "StopAndDestroyParticles", true, ( _, _ ) => true );
		AddStop( "StopParticleEmission", false, ( _, _ ) => true );
		AddStop( "StopParticlesNamed", true, ( call, system ) => system.Name == call.String( 2 ) );
		AddStop( "StopParticlesWithNameAndAttachment", true, ( call, system ) => system.Name == call.String( 2 ) && system.Attachment == call.Integer( 3 ) );
		AddSystems( api );
	}

	private void AddSystems( LuaApi api )
	{
		LuaParticleSystem Get( LuaCall call )
		{
			return call.Object<LuaParticleSystem>( 1, CLASS );
		}

		void Set( string name, Action<LuaCall, LuaParticleSystem> set )
		{
			api.Add( $"{CLASS}:{name}", call =>
			{
				set( call, Get( call ) );
				return call.Return();
			} );
		}

		// turns it so that one of its axes points somewhere, if that is its first point
		void SetAxis( LuaCall call, LuaParticleSystem system, Vector direction )
		{
			if ( call.Integer( 2 ) == 0 )
				system.Angles = direction;
		}

		api.Add( $"{CLASS}:IsValid", call => call.Return( Get( call ).IsRunning ) );
		api.Add( $"{CLASS}:IsFinished", call => call.Return( Get( call ).IsStopped || !Get( call ).IsRunning ) );
		api.Add( $"{CLASS}:GetEffectName", call => call.Return( Get( call ).Name ) );
		api.Add( $"{CLASS}:GetOwner", call => call.Return( Get( call ).Owner ?? lua.Entities.Null ) );
		api.Add( $"{CLASS}:GetHighestControlPoint", call => call.Return( Get( call ).Points.Keys.Concat( Get( call ).PointOwners.Keys ).DefaultIfEmpty( 0 ).Max() ) );
		api.Add( $"{CLASS}:GetAutoUpdateBBox", call => call.Return( LuaValue.True ) );
		api.Add( $"{CLASS}:GetRenderBounds", call => call.Return( VectorApi.Make( api, new Vector( -AXIS_SIZE ) ), VectorApi.Make( api, new Vector( AXIS_SIZE ) ) ) );
		api.Add( $"{CLASS}:GetShouldSimulate", call => call.Return( Get( call ).IsSimulated ) );
		api.Add( $"{CLASS}:IsViewModelEffect", call => call.Return( Get( call ).IsInView ) );
		Set( "SetShouldSimulate", ( call, system ) =>
		{
			system.IsSimulated = call[2].IsTrue;

			if ( system.Shown is { } shown )
				shown.IsPaused = !system.IsSimulated;
		} );
		Set( "SetIsViewModelEffect", ( call, system ) => system.IsInView = call[2].IsTrue );
		Set( "SetControlPoint", ( call, system ) => system.Points[ReadPoint( call )] = call.Vector( 3 ) );
		Set( "SetControlPointEntity", ( call, system ) => system.PointOwners[ReadPoint( call )] = call.Entity( 3 ) );
		Set( "AddControlPoint", ( call, system ) =>
		{
			system.PointOwners[ReadPoint( call )] = call.Entity( 3 );

			if ( !call[6].IsNil )
				system.Points[ReadPoint( call )] = call.Vector( 6 );
		} );
		Set( "SetControlPointOrientation", ( call, system ) => SetAxis( call, system, call[3].Reference is LuaVector { IsAngle: true } angles ? angles.Value : SourceMath.GetAngles( call.Vector( 3 ), -Vector.Cross( call.Vector( 3 ), call.Vector( 4 ) ), call.Vector( 5 ) ) ) );
		Set( "SetControlPointForwardVector", ( call, system ) => SetAxis( call, system, SourceMath.GetAngles( call.Vector( 3 ) ) ) );
		Set( "StartEmission", ( _, system ) => Show( system ) );
		Set( "Restart", ( _, system ) =>
		{
			Stop( system, true );
			Show( system );
		} );
		Set( "StopEmission", ( call, system ) => Stop( system, call[3].IsTrue ) );
		Set( "StopEmissionAndDestroyImmediately", ( _, system ) => Stop( system, true ) );
		Set( "SetShouldDraw", ( call, system ) =>
		{
			if ( system.Shown is { } shown )
				shown.IsHidden = !call[2].IsTrue;
		} );

		// it is always drawn with the world, at the place of its first point
		foreach ( var name in new[] { "Render", "SetSortOrigin", "SetControlPointParent", "SetControlPointRightVector", "SetControlPointUpVector" } )
		{
			Set( name, ( _, _ ) => { } );
		}
	}

	// moves every system along with what it is on
	public void Think()
	{
		foreach ( var system in running )
		{
			if ( system.Owner is { IsValid: false } || system.End < lua.Time )
				Stop( system, false );
			else if ( system.IsRunning )
				Place( system );
		}

		running.RemoveAll( system => !system.IsRunning );

		foreach ( var particles in shown )
		{
			particles.Update( (float)lua.FrameTime );
		}

		shown.RemoveAll( particles => !particles.IsRunning );
	}

	public void Draw()
	{
		foreach ( var particles in shown )
		{
			particles.Draw();
		}
	}

	// starts a system the way its file says, or something that resembles it, giving null if that is over at once
	public IGameParticles Begin( string name )
	{
		if ( Library.Find( name ) is not { } definition )
			return lua.World.StartParticles( name );

		var particles = new FileParticles( lua, definition );
		shown.Add( particles );
		return particles;
	}

	// starts a system the server tells of, returning false if it is not known here
	public bool TryShow( in EffectRequest request, bool is_on_entity )
	{
		if ( Library.Find( request.Name ) is null )
			return false;

		Start( is_on_entity ? Attach( request.Name, request.DamageType, request.Entity, request.Attachment, Vector.Zero ) : new LuaParticleSystem { Name = request.Name, Offset = request.Origin, Angles = request.Angles } );
		return true;
	}

	private LuaParticleSystem Attach( string name, int type, LuaEntity entity, int attachment, Vector offset )
	{
		if ( entity is not { IsValid: true } || type == WORLD )
			return new LuaParticleSystem { Name = name, Offset = offset };

		var is_point = type is POINT or POINT_FOLLOW;

		if ( type is FOLLOW or POINT_FOLLOW )
			return new LuaParticleSystem { Name = name, Owner = entity, Attachment = is_point ? attachment : 0, Follows = true, Offset = offset };

		var (position, angles) = is_point ? lua.GetAttachmentPlace( entity, attachment ) : lua.GetPlace( entity );
		return new LuaParticleSystem { Name = name, Owner = entity, Attachment = attachment, Offset = (type == CUSTOM ? Vector.Zero : position) + offset, Angles = angles };
	}

	// starts a system no script can stop, which ends by itself even if it is not known here
	private void StartOnce( LuaParticleSystem system )
	{
		if ( Library.Find( system.Name ) is null )
		{
			system.End = lua.Time + STAND_IN_SECONDS;

			if ( running.Find( other => other.End > lua.Time && other.Name == system.Name && other.Owner == system.Owner && Vector.Distance( other.Offset, system.Offset ) < SAME_PLACE ) is { } same )
			{
				(same.End, same.Offset, same.Angles) = (system.End, system.Offset, system.Angles);
				return;
			}
		}

		Start( system );
	}

	private LuaParticleSystem Start( LuaParticleSystem system )
	{
		system.Meta = lua.Api.GetClass( CLASS );
		Show( system );
		return system;
	}

	private void Show( LuaParticleSystem system )
	{
		if ( system.IsRunning && !system.IsStopped || running.Count >= MAX_SYSTEMS )
			return;

		var (position, angles) = GetPlace( system );
		system.IsStopped = false;
		system.Shown = Begin( system.Name );

		if ( system.Shown is null )
		{
			lua.World.ShowEffect( new EffectRequest( system.Name, position ) { Start = position, Normal = SourceMath.GetAxes( angles ).Forward, Angles = angles, Entity = system.Owner, Attachment = system.Attachment } );
			return;
		}

		Place( system );

		if ( !running.Contains( system ) )
			running.Add( system );
	}

	private void Stop( LuaParticleSystem system, bool at_once )
	{
		system.IsStopped = true;
		system.Shown?.Stop( at_once );
	}

	private void Place( LuaParticleSystem system )
	{
		var (position, angles) = GetPlace( system );
		system.Shown.Place( position, angles, 1 );

		foreach ( var (number, point) in system.Points.Where( pair => pair.Key > 0 && !system.PointOwners.ContainsKey( pair.Key ) ) )
		{
			system.Shown.SetPoint( number, point, Vector.Zero );
		}

		foreach ( var (number, entity) in system.PointOwners.Where( pair => pair.Key > 0 && pair.Value.IsValid ) )
		{
			var place = lua.GetPlace( entity );
			system.Shown.SetPoint( number, place.Position, place.Angles, EntityApi.GetBounds( lua, entity ) );
		}
	}

	private (Vector Position, Vector Angles) GetPlace( LuaParticleSystem system )
	{
		if ( system.PointOwners.TryGetValue( 0, out var owner ) && owner.IsValid )
			return lua.GetPlace( owner );

		if ( system.Points.TryGetValue( 0, out var point ) )
			return (point, system.Angles);

		if ( !system.Follows )
			return (system.Offset, system.Angles);

		var (position, angles) = lua.GetAttachmentPlace( system.Owner, system.Attachment );
		return (position + SourceMath.Rotate( system.Offset, angles ), SourceMath.Combine( angles, system.Angles ));
	}

	private static int ReadPoint( LuaCall call )
	{
		return Math.Clamp( call.Integer( 2 ), 0, 63 );
	}
}
