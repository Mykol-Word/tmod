using System;
using Vector = System.Numerics.Vector3;

// gmod's functions about solid bodies, which servers keep to themselves and clients only have for what lua makes
public static class PhysicsApi
{
	private const int CLASS = 12;
	private const int SHAPE_CLASS = 42;
	private const string CLIENT_PROP = "class C_PhysPropClientside";
	private const float METRES = 0.0254f;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		api.AddClass( "PhysObj", CLASS );
		api.AddClass( "PhysCollide", SHAPE_CLASS );
		AddEntity( lua );
		AddMotion( lua );
		AddState( lua );
		AddShapes( lua );
	}

	// adds how entities get solid bodies
	private static void AddEntity( ClientLua lua )
	{
		var api = lua.Api;
		var none = new LuaPhysics( lua, lua.Entities.Null, Vector.Zero, Vector.Zero ) { Meta = api.GetClass( "PhysObj" ), IsValid = false };

		int Make( LuaCall call, LuaEntity entity, Vector mins, Vector maxs )
		{
			if ( entity.Physics is { } old )
				old.IsValid = false;

			entity.Physics = new LuaPhysics( lua, entity, mins, maxs ) { Meta = api.GetClass( "PhysObj" ) };

			if ( lua.FindModel( entity )?.Details.Solids is { Count: > 0 } solids )
				entity.Physics.Mass = solids.Sum( solid => solid.Mass );
			return call.Return( LuaValue.True );
		}

		api.Add( "Entity:PhysicsInit", call =>
		{
			var entity = call.Entity( 1 );

			if ( call.Integer( 2 ) == 0 )
				return Drop( call, entity );

			var (mins, maxs) = EntityApi.GetBounds( lua, entity );
			return Make( call, entity, mins, maxs );
		} );

		foreach ( var name in new[] { "PhysicsInitStatic", "PhysicsInitShadow" } )
		{
			api.Add( $"Entity:{name}", call =>
			{
				var entity = call.Entity( 1 );
				var (mins, maxs) = EntityApi.GetBounds( lua, entity );
				Make( call, entity, mins, maxs );
				entity.Physics.IsMovable = false;
				return call.Return( LuaValue.True );
			} );
		}

		api.Add( "Entity:PhysicsInitBox", call => Make( call, call.Entity( 1 ), call.Vector( 2 ), call.Vector( 3 ) ) );
		api.Add( "Entity:PhysicsInitSphere", call => Make( call, call.Entity( 1 ), new Vector( (float)-call.Number( 2 ) ), new Vector( (float)call.Number( 2 ) ) ) );

		foreach ( var name in new[] { "PhysicsInitConvex", "PhysicsInitMultiConvex", "PhysicsFromMesh" } )
		{
			api.Add( $"Entity:{name}", call =>
			{
				var points = ReadPoints( call.Table( 2 ) ).ToList();
				return points.Count == 0 ? call.Return( LuaValue.False ) : Make( call, call.Entity( 1 ), points.Aggregate( Vector.Min ), points.Aggregate( Vector.Max ) );
			} );
		}

		// props only this client has fall as soon as they are spawned
		api.Add( "Entity:Spawn", call =>
		{
			var entity = call.Entity( 1 );

			if ( entity.ClassName != CLIENT_PROP || entity.Physics is not null )
				return call.Return();

			var (mins, maxs) = EntityApi.GetBounds( lua, entity );
			Make( call, entity, mins, maxs );
			entity.Physics.Wake();
			return call.Return();
		} );

		api.Add( "Entity:PhysicsDestroy", call => Drop( call, call.Entity( 1 ) ) );
		api.AddGet( "Entity:GetPhysicsObject", entity => entity.Physics ?? none );
		api.AddGet( "Entity:GetPhysicsObjectCount", entity => entity.Physics is null ? 0 : 1 );
		api.Add( "Entity:GetPhysicsObjectNum", call => call.Return( call.Integer( 2 ) == 0 ? call.Entity( 1 ).Physics ?? none : none ) );
		api.Add( "PhysObj:IsValid", call => call.Return( call.Object<LuaPhysics>( 1, "PhysObj" ).IsValid ) );
		api.Add( "PhysObj:__tostring", call => call.Return( call.Object<LuaPhysics>( 1, "PhysObj" ) is { IsValid: true } body ? $"PhysObj [{body.Entity.ClassName}]" : "[NULL PHYSOBJ]" ) );
	}

	private static int Drop( LuaCall call, LuaEntity entity )
	{
		if ( entity.Physics is { } body )
			body.IsValid = false;

		entity.Physics = null;
		return call.Return();
	}

	// adds where bodies are, how they move and what pushes them
	private static void AddMotion( ClientLua lua )
	{
		var api = lua.Api;

		LuaValue Point( Vector value )
		{
			return VectorApi.Make( api, value );
		}

		api.AddBodyGet( "GetPos", body => Point( body.Position ) );
		api.AddBodyGet( "GetShadowPos", body => Point( body.Position ) );
		api.AddBodyGet( "GetAngles", body => AngleApi.Make( api, body.Angles ) );
		api.AddBodyGet( "GetShadowAngles", body => AngleApi.Make( api, body.Angles ) );
		api.AddBodyGet( "GetVelocity", body => Point( body.Velocity ) );
		api.AddBodyGet( "GetAngleVelocity", body => Point( body.Spin ) );
		api.AddBodyGet( "GetPositionMatrix", body =>
		{
			var matrix = new LuaMatrix { Meta = api.GetClass( "VMatrix" ), Translation = body.Position };
			matrix.SetAxes( body.Angles, Vector.One );
			return matrix;
		} );
		api.AddBodySet( "SetPos", ( call, body ) => body.Place( call.Vector( 2 ), body.Angles ) );
		api.AddBodySet( "SetAngles", ( call, body ) => body.Place( body.Position, call.Angle( 2 ) ) );

		foreach ( var name in new[] { "SetVelocity", "SetVelocityInstantaneous" } )
		{
			api.AddBodySet( name, ( call, body ) => body.Velocity = call.Vector( 2 ), true );
		}

		foreach ( var name in new[] { "SetAngleVelocity", "SetAngleVelocityInstantaneous" } )
		{
			api.AddBodySet( name, ( call, body ) => body.Spin = call.Vector( 2 ), true );
		}

		api.AddBodySet( "AddVelocity", ( call, body ) => body.Velocity += call.Vector( 2 ), true );
		api.AddBodySet( "AddAngleVelocity", ( call, body ) => body.Spin += call.Vector( 2 ), true );
		api.AddBodySet( "ApplyForceCenter", ( call, body ) => body.Velocity += call.Vector( 2 ) / body.Mass, true );
		api.AddBodySet( "ApplyForceOffset", ( call, body ) => body.Push( call.Vector( 2 ), call.Vector( 3 ) ) );
		api.AddBodySet( "ApplyTorqueCenter", ( call, body ) => body.Twist( call.Vector( 2 ) ) );
		api.AddBodySet( "UpdateShadow", ( call, body ) => body.Place( call.Vector( 2 ), call.Angle( 3 ) ) );
		api.AddBodySet( "ComputeShadowControl", ( call, body ) =>
		{
			var wanted = call.Table( 2 );
			var seconds = wanted["secondstoarrive"].TryNumber( out var number ) ? Math.Max( (float)number, lua.FrameTime ) : lua.FrameTime;

			if ( wanted["pos"].Reference is LuaVector place )
				body.Velocity = (place.Value - body.Position) / (float)seconds;

			if ( wanted["angle"].Reference is LuaVector angles )
				body.Place( body.Position, SourceMath.Mix( body.Angles, angles.Value, (float)Math.Min( 1, lua.FrameTime / seconds ) ) );
		}, true );
		api.AddBody( "CalculateForceOffset", ( call, body ) => call.Return( Point( call.Vector( 2 ) ), Point( body.GetSpin( call.Vector( 2 ), call.Vector( 3 ) ) * body.Inertia ) ) );
		api.AddBody( "CalculateVelocityOffset", ( call, body ) => call.Return( Point( call.Vector( 2 ) / body.Mass ), Point( body.GetSpin( call.Vector( 2 ), call.Vector( 3 ) ) ) ) );
		api.AddBody( "GetVelocityAtPoint", ( call, body ) => call.Return( Point( body.Velocity + Vector.Cross( SourceMath.Rotate( body.Spin, body.Angles ) * (MathF.PI / 180), call.Vector( 2 ) - body.WorldMiddle ) ) ) );
		api.AddBody( "LocalToWorld", ( call, body ) => call.Return( Point( body.Position + SourceMath.Rotate( call.Vector( 2 ), body.Angles ) ) ) );
		api.AddBody( "LocalToWorldVector", ( call, body ) => call.Return( Point( SourceMath.Rotate( call.Vector( 2 ), body.Angles ) ) ) );
		api.AddBody( "WorldToLocal", ( call, body ) => call.Return( Point( SourceMath.Unrotate( call.Vector( 2 ) - body.Position, body.Angles ) ) ) );
		api.AddBody( "WorldToLocalVector", ( call, body ) => call.Return( Point( SourceMath.Unrotate( call.Vector( 2 ), body.Angles ) ) ) );
		api.AddBody( "RotateAroundAxis", ( call, body ) => call.Return( AngleApi.Make( api, SourceMath.RotateAroundAxis( body.Angles, call.Vector( 2 ), (float)call.Number( 3 ) ) ) ) );
		api.AddBody( "AlignAngles", ( call, body ) => call.Return( AngleApi.Make( api, SourceMath.Combine( call.Angle( 3 ), SourceMath.Separate( call.Angle( 2 ), body.Angles ) ) ) ) );
	}

	// adds what bodies are made of and which rules they follow
	private static void AddState( ClientLua lua )
	{
		var api = lua.Api;

		void AddSwitch( string get, string set, Func<LuaPhysics, bool> read, Action<LuaPhysics, bool> write )
		{
			api.AddBodyGet( get, body => read( body ) );
			api.AddBodySet( set, ( call, body ) => write( body, call[2].IsTrue ) );
		}

		void AddAmount( string name, Func<LuaPhysics, float> read, Action<LuaPhysics, float> write )
		{
			api.AddBodyGet( $"Get{name}", body => read( body ) );
			api.AddBodySet( $"Set{name}", ( call, body ) => write( body, (float)call.Number( 2 ) ) );
		}

		AddSwitch( "IsMotionEnabled", "EnableMotion", body => body.IsMovable, ( body, value ) => body.IsMovable = value );
		AddSwitch( "IsGravityEnabled", "EnableGravity", body => body.HasGravity, ( body, value ) => body.HasGravity = value );
		AddSwitch( "IsDragEnabled", "EnableDrag", body => body.HasDrag, ( body, value ) => body.HasDrag = value );
		AddSwitch( "IsCollisionEnabled", "EnableCollisions", body => body.IsSolid, ( body, value ) => body.IsSolid = value );
		AddAmount( "Mass", body => body.Mass, ( body, value ) => body.Mass = Math.Clamp( value, 0.1f, 50000 ) );
		AddAmount( "BuoyancyRatio", body => body.Buoyancy, ( body, value ) => body.Buoyancy = value );
		AddAmount( "Contents", body => body.Contents, ( body, value ) => body.Contents = (int)value );
		api.AddBodyGet( "IsMoveable", body => body.IsMovable );
		api.AddBodyGet( "IsAsleep", body => body.IsAsleep );
		api.AddBodyGet( "IsPenetrating", _ => LuaValue.False );
		api.AddBodySet( "Wake", ( call, body ) => body.Wake() );
		api.AddBodySet( "Sleep", ( call, body ) => body.IsAsleep = true );
		api.AddBodySet( "RecheckCollisionFilter", ( call, body ) => { } );
		api.AddBodySet( "OutputDebugInfo", ( call, body ) => { } );
		api.AddBodySet( "SetDragCoefficient", ( call, body ) => { } );
		api.AddBodySet( "SetAngleDragCoefficient", ( call, body ) => { } );
		api.AddBodyGet( "GetEntity", body => body.Entity );
		api.AddBodyGet( "GetIndex", _ => 0 );
		api.AddBodyGet( "GetName", body => lua.GetModel( body.Entity ) );
		api.AddBodyGet( "GetMaterial", body => body.Material );
		api.AddBodySet( "SetMaterial", ( call, body ) => body.Material = call.String( 2 ) );
		api.AddBody( "GetDamping", ( call, body ) => call.Return( body.Damping, body.SpinDamping ) );
		api.AddBodyGet( "GetSpeedDamping", body => body.Damping );
		api.AddBodyGet( "GetRotDamping", body => body.SpinDamping );
		api.AddBodySet( "SetDamping", ( call, body ) => (body.Damping, body.SpinDamping) = ((float)call.Number( 2 ), (float)call.Number( 3, 0 )) );
		api.AddBodyGet( "GetInertia", body => VectorApi.Make( api, body.Inertia ) );
		api.AddBodySet( "SetInertia", ( call, body ) => body.OwnInertia = call.Vector( 2 ) );
		api.AddBodyGet( "GetInvInertia", body => VectorApi.Make( api, Vector.One / body.Inertia ) );
		api.AddBodyGet( "GetInvMass", body => 1 / body.Mass );
		api.AddBodyGet( "GetMassCenter", body => VectorApi.Make( api, body.Middle ) );
		api.AddBodyGet( "GetEnergy", body => body.Mass * (body.Velocity * METRES).LengthSquared() / 2 );
		api.AddBodyGet( "GetVolume", body => (body.Maxs - body.Mins) is var size ? size.X * size.Y * size.Z : 0 );
		api.AddBodyGet( "GetSurfaceArea", body => (body.Maxs - body.Mins) is var size ? 2 * (size.X * size.Y + size.Y * size.Z + size.X * size.Z) : 0 );
		api.AddBody( "GetAABB", ( call, body ) => call.Return( VectorApi.Make( api, body.Mins ), VectorApi.Make( api, body.Maxs ) ) );
		api.AddBodyGet( "GetMesh", body => MakeMesh( api, body.Mins, body.Maxs ) );
		api.AddBodyGet( "GetMeshConvexes", body =>
		{
			var list = new LuaTable();
			list.Add( MakeMesh( api, body.Mins, body.Maxs ) );
			return list;
		} );
		api.AddBody( "HasGameFlag", ( call, body ) => call.Return( (body.GameFlags & call.Integer( 2 )) != 0 ) );
		api.AddBodySet( "AddGameFlag", ( call, body ) => body.GameFlags |= call.Integer( 2 ) );
		api.AddBodySet( "ClearGameFlag", ( call, body ) => body.GameFlags &= ~call.Integer( 2 ) );
	}

	// adds shapes that are only there to be traced against
	private static void AddShapes( ClientLua lua )
	{
		var api = lua.Api;

		LuaSolid Make( Vector mins, Vector maxs )
		{
			return new LuaSolid { Meta = api.GetClass( "PhysCollide" ), Mins = mins, Maxs = maxs, IsValid = mins.X < maxs.X && mins.Y < maxs.Y && mins.Z < maxs.Z };
		}

		api.Add( "Global.CreatePhysCollideBox", call => call.Return( Make( call.Vector( 1 ), call.Vector( 2 ) ) ) );
		api.Add( "Global.CreatePhysCollidesFromModel", call =>
		{
			if ( lua.World.FindModel( call.String( 1 ) ) is not { } model )
				return call.Return();

			var list = new LuaTable();
			list.Add( Make( model.Mins, model.Maxs ) );
			return call.Return( list );
		} );
		api.Add( "PhysCollide:IsValid", call => call.Return( call.Object<LuaSolid>( 1, "PhysCollide" ).IsValid ) );
		api.Add( "PhysCollide:Destroy", call =>
		{
			call.Object<LuaSolid>( 1, "PhysCollide" ).IsValid = false;
			return call.Return();
		} );
		api.Add( "PhysCollide:TraceBox", call =>
		{
			var solid = call.Object<LuaSolid>( 1, "PhysCollide" );
			var (start, end, mins, maxs) = (call.Vector( 4 ), call.Vector( 5 ), call.Vector( 6 ), call.Vector( 7 ));
			var turn = SourceMath.GetAxes( call.Angle( 3 ) );
			var half = (maxs - mins) / 2;

			// the box is seen from the shape, where it is as large as it reaches along each side
			var reach = new Vector( Reach( turn.Forward, half ), Reach( turn.Left, half ), Reach( turn.Up, half ) );
			var from = SourceMath.Unrotate( start + (mins + maxs) / 2 - call.Vector( 2 ), call.Angle( 3 ) );
			var path = SourceMath.Unrotate( end - start, call.Angle( 3 ) );

			if ( GameApi.HitBox( from, path, solid.Mins - reach, solid.Maxs + reach ) is not { } fraction )
				return call.Return( LuaValue.False, VectorApi.Make( api, Vector.Zero ), 1 );

			var normal = GetFace( from + path * fraction, solid.Mins - reach, solid.Maxs + reach );
			return call.Return( VectorApi.Make( api, start + (end - start) * fraction ), VectorApi.Make( api, SourceMath.Rotate( normal, call.Angle( 3 ) ) ), fraction );
		} );
	}

	private static float Reach( Vector axis, Vector half )
	{
		return Vector.Dot( Vector.Abs( axis ), half );
	}

	// returns the direction of the side of a box that a point on it is on
	private static Vector GetFace( Vector point, Vector low, Vector high )
	{
		var (best, face) = (float.MaxValue, Vector.UnitZ);

		foreach ( var axis in new[] { Vector.UnitX, Vector.UnitY, Vector.UnitZ } )
		{
			foreach ( var (corner, direction) in new[] { (high, axis), (low, -axis) } )
			{
				var distance = MathF.Abs( Vector.Dot( point - corner, axis ) );

				if ( distance < best )
					(best, face) = (distance, direction);
			}
		}

		return face;
	}

	// returns the triangles of a box as lua reads them, one corner after another
	private static LuaTable MakeMesh( LuaApi api, Vector mins, Vector maxs )
	{
		var mesh = new LuaTable();

		foreach ( var (axis, side) in new[] { (0, 0), (0, 1), (1, 0), (1, 1), (2, 0), (2, 1) } )
		{
			foreach ( var (u, v) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) } )
			{
				var part = Vector.Zero;
				part[axis] = side;
				part[(axis + 1) % 3] = side == 1 ? u : v;
				part[(axis + 2) % 3] = side == 1 ? v : u;
				mesh.Add( new LuaTable { ["pos"] = VectorApi.Make( api, mins + (maxs - mins) * part ) } );
			}
		}

		return mesh;
	}

	// returns every point in a list of points, corners or lists of those
	private static IEnumerable<Vector> ReadPoints( LuaTable list )
	{
		for ( var i = 1; i <= list.Length; i++ )
		{
			if ( list[i].Reference is LuaVector point )
				yield return point.Value;
			else if ( list[i].Table is not { } inner )
				continue;
			else if ( inner["pos"].Reference is LuaVector corner )
				yield return corner.Value;
			else
			{
				foreach ( var found in ReadPoints( inner ) )
				{
					yield return found;
				}
			}
		}
	}

	private static void AddBody( this LuaApi api, string name, Func<LuaCall, LuaPhysics, int> run )
	{
		api.Add( $"PhysObj:{name}", call => call.Object<LuaPhysics>( 1, "PhysObj" ) is { IsValid: true } body ? run( call, body ) : throw new LuaException( (LuaValue)"Tried to use a NULL physics object!" ) );
	}

	private static void AddBodyGet( this LuaApi api, string name, Func<LuaPhysics, LuaValue> get )
	{
		api.AddBody( name, ( call, body ) => call.Return( get( body ) ) );
	}

	private static void AddBodySet( this LuaApi api, string name, Action<LuaCall, LuaPhysics> set, bool wakes = false )
	{
		api.AddBody( name, ( call, body ) =>
		{
			set( call, body );

			if ( wakes )
				body.Wake();

			return call.Return();
		} );
	}
}
