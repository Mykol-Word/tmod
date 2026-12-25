using System;
using Vector = System.Numerics.Vector3;

// the solid body of an entity as lua holds it, which moves by itself if only this client has the entity
public sealed class LuaPhysics : LuaUserdata
{
	private const uint MASK_SOLID = 0x200400B;
	private const float MAX_STEP = 0.05f;
	private const float BOUNCE = 0.35f;
	private const float GRIP = 0.6f;
	private const float REST_SPEED = 12;
	private const float FLOOR = 0.7f;
	private const float FLAT = 90;
	private const float SETTLE_SPEED = 10;
	private const float METRES = 0.0254f;
	private const float STANDARD_DENSITY = 0.0016f;
	private const float DRAG = 0.05f;
	private const float SMALL = 0.0001f;

	// rolling over makes a sound and tells lua from this speed on
	private const float NOTICED_SPEED = 30;

	private readonly ClientLua lua;

	public LuaEntity Entity { get; }
	public bool IsValid { get; set; } = true;

	// the corners of what is solid, in the entity's own space
	public Vector Mins { get; init; }
	public Vector Maxs { get; init; }
	public Vector Velocity { get; set; }

	// how fast it turns around each of its own axes, in degrees
	public Vector Spin { get; set; }
	public float Mass { get; set; }
	public float Damping { get; set; }
	public float SpinDamping { get; set; }
	public float Buoyancy { get; set; }
	public string Material { get; set; } = "default";
	public bool IsMovable { get; set; } = true;
	public bool HasGravity { get; set; } = true;
	public bool HasDrag { get; set; } = true;
	public bool IsSolid { get; set; } = true;
	public bool IsAsleep { get; set; } = true;
	public int Contents { get; set; } = 1;
	public int GameFlags { get; set; }

	// how hard it is to turn around each axis, or nothing to go by its size
	public Vector? OwnInertia { get; set; }

	public override string Kind => "PhysObj";

	public Vector Position => lua.GetPlace( Entity ).Position;
	public Vector Angles => lua.GetPlace( Entity ).Angles;
	public Vector Middle => (Mins + Maxs) / 2;
	public Vector WorldMiddle => Position + SourceMath.Rotate( Middle, Angles );

	public Vector Inertia
	{
		get
		{
			var size = (Maxs - Mins) * METRES;
			return OwnInertia ?? new Vector( size.Y * size.Y + size.Z * size.Z, size.X * size.X + size.Z * size.Z, size.X * size.X + size.Y * size.Y ) * (Mass / 12);
		}
	}

	public LuaPhysics( ClientLua lua, LuaEntity entity, Vector mins, Vector maxs )
	{
		this.lua = lua;
		Entity = entity;
		Mins = mins;
		Maxs = maxs;
		var size = maxs - mins;
		Mass = Math.Clamp( size.X * size.Y * size.Z * STANDARD_DENSITY, 1, 50000 );
	}

	public void Wake()
	{
		IsAsleep = false;
	}

	public void Place( Vector position, Vector angles )
	{
		if ( Entity.Source is not null )
			return;

		Entity.Position = position;
		Entity.Angles = angles;
	}

	// pushes it at a point of the world, which also turns it
	public void Push( Vector force, Vector point )
	{
		Velocity += force / Mass;
		Spin += GetSpin( force, point );
		Wake();
	}

	// turns it by a force around an axis of the world
	public void Twist( Vector torque )
	{
		Spin += Divide( SourceMath.Unrotate( torque, Angles ), Inertia );
		Wake();
	}

	// returns how much a push at a point changes the speed at which it turns
	public Vector GetSpin( Vector force, Vector point )
	{
		var torque = Vector.Cross( (point - WorldMiddle) * METRES, force * METRES );
		return Divide( SourceMath.Unrotate( torque, Angles ), Inertia ) * (180 / MathF.PI);
	}

	// moves it for part of a second
	public void Update( float seconds, Vector gravity )
	{
		if ( Entity.Source is not null || Entity.Parent is { IsValid: true } || IsAsleep || !IsMovable )
			return;

		seconds = Math.Min( seconds, MAX_STEP );
		Velocity += HasGravity ? gravity * seconds : Vector.Zero;
		Velocity *= MathF.Max( 0, 1 - (Damping + (HasDrag ? DRAG : 0)) * seconds );
		Spin *= MathF.Max( 0, 1 - (SpinDamping + (HasDrag ? DRAG : 0)) * seconds );

		var turning = SourceMath.Rotate( Spin, Angles );
		var speed = turning.Length();
		var angles = speed > SMALL ? SourceMath.RotateAroundAxis( Angles, turning / speed, speed * seconds ) : Angles;
		var position = Position;

		if ( IsSolid )
			position = Move( position, ref angles, seconds );
		else
			position += Velocity * seconds;

		Place( position, angles );
	}

	// returns where it ends up after bouncing off what is in its way
	private Vector Move( Vector position, ref Vector angles, float seconds )
	{
		var (mins, maxs) = GetBox( angles );
		var end = position + Velocity * seconds;
		var hit = lua.World.Trace( new TraceQuery( position, end, mins, maxs, MASK_SOLID, false, entity => entity.Class.FindSlot( "m_angEyeAngles[0]" ) < 0 ) );

		if ( hit.StartsSolid || !hit.IsHit )
			return end;

		var into = Vector.Dot( Velocity, hit.Normal );
		var before = Velocity;
		var along = Velocity - hit.Normal * into;
		Velocity = along * GRIP - hit.Normal * (into * BOUNCE);
		Spin *= GRIP;

		if ( -into > NOTICED_SPEED )
			Tell( before, -into, position + (end - position) * hit.Fraction, hit );

		if ( hit.Normal.Z > FLOOR )
		{
			angles = Settle( angles, seconds );

			if ( Velocity.Length() < REST_SPEED && Vector.Distance( angles, GetFlat( angles ) ) < 1 )
			{
				(Velocity, Spin) = (Vector.Zero, Vector.Zero);
				IsAsleep = true;
			}
		}

		return position + (end - position) * hit.Fraction + hit.Normal * SMALL;
	}

	// tells the entity's script that it hit something
	private void Tell( Vector before, float speed, Vector point, in TraceHit hit )
	{
		var api = lua.Api;
		var data = new LuaTable
		{
			["HitPos"] = VectorApi.Make( api, point ),
			["HitNormal"] = VectorApi.Make( api, -hit.Normal ),
			["HitEntity"] = hit.Entity is null ? lua.Entities.FindIndex( 0 ) : lua.Entities.Find( hit.Entity ),
			["OurOldVelocity"] = VectorApi.Make( api, before ),
			["OurNewVelocity"] = VectorApi.Make( api, Velocity ),
			["TheirOldVelocity"] = VectorApi.Make( api, Vector.Zero ),
			["Speed"] = speed,
			["DeltaTime"] = 1,
			["PhysObject"] = this
		};
		lua.Entities.CallScript( Entity, "PhysicsCollide", data, this );

		foreach ( var function in Entity.Callbacks.GetValueOrDefault( "PhysicsCollide" )?.Values.ToList() ?? [] )
		{
			lua.Call( function, Entity, data );
		}
	}

	// returns the upright box around it once turned
	private (Vector Mins, Vector Maxs) GetBox( Vector angles )
	{
		var (forward, left, up) = SourceMath.GetAxes( angles );
		var half = (Maxs - Mins) / 2;
		var reach = Vector.Abs( forward ) * half.X + Vector.Abs( left ) * half.Y + Vector.Abs( up ) * half.Z;
		var middle = SourceMath.Rotate( Middle, angles );
		return (middle - reach, middle + reach);
	}

	// returns angles on their way to lying flat on the floor
	private static Vector Settle( Vector angles, float seconds )
	{
		return Vector.Lerp( angles, GetFlat( angles ), Math.Min( 1, seconds * SETTLE_SPEED ) );
	}

	private static Vector GetFlat( Vector angles )
	{
		return new Vector( MathF.Round( angles.X / FLAT ) * FLAT, angles.Y, MathF.Round( angles.Z / FLAT ) * FLAT );
	}

	private static Vector Divide( Vector a, Vector b )
	{
		return new Vector( a.X / MathF.Max( b.X, SMALL ), a.Y / MathF.Max( b.Y, SMALL ), a.Z / MathF.Max( b.Z, SMALL ) );
	}
}

// a solid shape lua traces against by itself
public sealed class LuaSolid : LuaUserdata
{
	public Vector Mins { get; init; }
	public Vector Maxs { get; init; }
	public bool IsValid { get; set; } = true;

	public override string Kind => "PhysCollide";
}
