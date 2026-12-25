using System;
using Vector = System.Numerics.Vector3;

// a value of particles that functions can be pointed at, by source's numbers
public enum ParticleField
{
	Position = 0,
	Life = 1,
	Radius = 3,
	Rotation = 4,
	RotationSpeed = 5,
	Colour = 6,
	Alpha = 7,
	Created = 8,
	Sequence = 9,
	TrailLength = 10,
	Id = 11,
	Yaw = 12,
	SecondSequence = 13
}

// reads and changes particles by the number of a value
public static class ParticleFields
{
	// returns how many of the units files use make one of ours, as they have angles in degrees
	public static float GetUnit( ParticleField field )
	{
		return field is ParticleField.Rotation or ParticleField.RotationSpeed or ParticleField.Yaw ? MathF.PI / 180 : 1;
	}

	public static float Get( FileParticle particle, ParticleField field )
	{
		return field switch
		{
			ParticleField.Life => particle.Life,
			ParticleField.Radius => particle.Radius,
			ParticleField.Rotation => particle.Rotation,
			ParticleField.RotationSpeed => particle.RotationSpeed,
			ParticleField.Alpha => particle.Alpha,
			ParticleField.Created => particle.Created,
			ParticleField.Sequence => particle.Sequence,
			ParticleField.TrailLength => particle.TrailLength,
			ParticleField.Id => particle.Id,
			ParticleField.Yaw => particle.Yaw,
			ParticleField.SecondSequence => particle.SecondSequence,
			_ => 0
		};
	}

	public static void Set( FileParticle particle, ParticleField field, float value )
	{
		switch ( field )
		{
			case ParticleField.Life:
				particle.Life = value;
				break;
			case ParticleField.Radius:
				particle.Radius = value;
				break;
			case ParticleField.Rotation:
				particle.Rotation = value;
				break;
			case ParticleField.RotationSpeed:
				particle.RotationSpeed = value;
				break;
			case ParticleField.Alpha:
				particle.Alpha = Math.Clamp( value, 0, 1 );
				break;
			case ParticleField.Sequence:
				particle.Sequence = (int)value;
				break;
			case ParticleField.TrailLength:
				particle.TrailLength = value;
				break;
			case ParticleField.Yaw:
				particle.Yaw = value;
				break;
			case ParticleField.SecondSequence:
				particle.SecondSequence = (int)value;
				break;
		}
	}

	// adds to a value that has three parts, which are only the place and the colour
	public static void Add( FileParticle particle, ParticleField field, Vector change )
	{
		if ( field == ParticleField.Position )
			particle.Position += change;
		else if ( field == ParticleField.Colour )
			particle.Colour = Vector.Clamp( particle.Colour + change, Vector.Zero, Vector.One );
	}
}
