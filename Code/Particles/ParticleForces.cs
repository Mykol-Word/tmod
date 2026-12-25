using System;
using Vector = System.Numerics.Vector3;

// returns how a particle is pulled
public delegate Vector ParticleForce( ParticleSimulation system, FileParticle particle );

// keeps a particle where it may be, returning true if it had to be moved
public delegate bool ParticleConstraint( ParticleSimulation system, FileParticle particle );

// what pushes particles around and what holds them, by the names valve's particle files use
public static class ParticleForces
{
	private const string POINT = "control point number";
	private const float SURFACE_GAP = 0.1f;

	private static readonly Dictionary<string, Func<DmxElement, ParticleForce>> FORCES = new( StringComparer.OrdinalIgnoreCase )
	{
		["random force"] = Shake,
		["twist around axis"] = Twist,
		["Pull towards control point"] = Pull
	};

	private static readonly Dictionary<string, Func<DmxElement, ParticleConstraint>> CONSTRAINTS = new( StringComparer.OrdinalIgnoreCase )
	{
		["Collision via traces"] = Collide,
		["Prevent passing through a plane"] = StayAbove,
		["Constrain distance to control point"] = StayNear
	};

	public static ParticleForce Find( DmxElement values )
	{
		return FORCES.GetValueOrDefault( values.GetText( "functionName" ) )?.Invoke( values );
	}

	public static ParticleConstraint FindConstraint( DmxElement values )
	{
		return CONSTRAINTS.GetValueOrDefault( values.GetText( "functionName" ) )?.Invoke( values );
	}

	private static ParticleForce Shake( DmxElement values )
	{
		var (low, high) = (values.GetVector( "min force" ), values.GetVector( "max force" ));
		return ( system, _ ) => system.GetRandom( low, high );
	}

	private static ParticleForce Twist( DmxElement values )
	{
		var amount = values.GetFloat( "amount of force" );
		var axis = SourceMath.Normalize( values.GetVector( "twist axis", Vector.UnitZ ) );
		var is_local = values.GetBool( "object local space axis 0/1" );

		return ( system, particle ) =>
		{
			var point = system.GetPoint( 0 );
			var around = is_local ? SourceMath.Rotate( axis, point.Angles ) : axis;
			return SourceMath.Normalize( Vector.Cross( particle.Position - point.Position, around ) ) * amount;
		};
	}

	private static ParticleForce Pull( DmxElement values )
	{
		var amount = values.GetFloat( "amount of force" );
		var power = values.GetFloat( "falloff power", 2 );
		var number = values.GetInt( POINT );

		return ( system, particle ) =>
		{
			var way = system.GetPoint( number ).Position - particle.Position;
			return SourceMath.Normalize( way ) * amount * MathF.Pow( Math.Max( 1, way.Length() ), -power );
		};
	}

	private static ParticleConstraint Collide( DmxElement values )
	{
		var (bounce, slide) = (values.GetFloat( "amount of bounce" ), values.GetFloat( "amount of slide" ));
		var size = values.GetFloat( "radius scale", 1 );
		var kills = values.GetBool( "kill particle on collision" );

		return ( system, particle ) =>
		{
			var step = particle.Position - particle.Previous;

			if ( step == Vector.Zero || !system.TryTrace() )
				return false;

			var reach = SourceMath.Normalize( step ) * particle.Radius * size;

			if ( system.World.Trace( particle.Previous, particle.Position + reach ) is not { } hit )
				return false;

			particle.IsDead |= kills;
			var into = hit.Normal * Vector.Dot( step, hit.Normal );
			var place = hit.Position + hit.Normal * Math.Max( SURFACE_GAP, -Vector.Dot( reach, hit.Normal ) );
			particle.Position = place;
			particle.Previous = place - ((step - into) * slide - into * bounce);
			return false;
		};
	}

	private static ParticleConstraint StayAbove( DmxElement values )
	{
		var number = values.GetInt( POINT );
		var (offset, way) = (values.GetVector( "plane point" ), values.GetVector( "plane normal", Vector.UnitZ ));
		var (is_place_global, is_way_global) = (values.GetBool( "global origin" ), values.GetBool( "global normal" ));

		return ( system, particle ) =>
		{
			var point = system.GetPoint( number );
			var normal = SourceMath.Normalize( is_way_global ? way : SourceMath.Rotate( way, point.Angles ) );
			var distance = Vector.Dot( particle.Position - (is_place_global ? offset : point.Position + SourceMath.Rotate( offset, point.Angles )), normal );

			if ( distance >= 0 )
				return false;

			particle.Position -= normal * distance;
			return true;
		};
	}

	private static ParticleConstraint StayNear( DmxElement values )
	{
		var number = values.GetInt( POINT );
		var offset = values.GetVector( "offset of center" );
		var is_global = values.GetBool( "global center point" );
		var (near, far) = (values.GetFloat( "minimum distance" ), values.GetFloat( "maximum distance", 100 ));

		return ( system, particle ) =>
		{
			var point = system.GetPoint( number );
			var middle = is_global ? offset : point.Position + SourceMath.Rotate( offset, point.Angles );
			var way = particle.Position - middle;
			var distance = way.Length();

			if ( distance >= near && distance <= far || distance == 0 )
				return false;

			particle.Position = middle + way / distance * Math.Clamp( distance, Math.Min( near, far ), Math.Max( near, far ) );
			return true;
		};
	}
}
