using System;

// gives the flashes, tracers and hits of guns that shoot energy the blue they have in source
public static class EnergyLook
{
	public const string GUN = "weapon_ar2";
	public const string TRACER = "AR2Tracer";
	public const string IMPACT = "AR2Impact";

	private const float GLOW = 2;
	private const float FLASH_BRIGHTNESS = 40;

	private static readonly Color COLOUR = new( 0.25f, 0.5f, 1f );

	// deeper, as the picture of a flash is yellow itself
	private static readonly Color FLASH = new( 0.05f, 0.28f, 1f );

	// the names of all blue tracers begin with one of these
	private static readonly string[] TRACERS = [TRACER, "AirboatGun", "GunshipTracer", "HelicopterTracer", "HunterTracer", "StriderTracer"];

	// returns true for the name of a tracer that is blue
	public static bool IsTracer( string name )
	{
		return TRACERS.Any( word => name.StartsWith( word, StringComparison.OrdinalIgnoreCase ) );
	}

	// has a shipped gun flash blue and throw no shells
	public static void Apply( BaseWeaponModel gun )
	{
		var flash = gun.MuzzleEffect.Clone( new CloneConfig { Parent = gun.GameObject, StartEnabled = false } );
		Tint( flash );
		gun.MuzzleEffect = flash;
		gun.EjectBrass = null;
	}

	// colours what an effect is made of
	public static void Tint( GameObject effect )
	{
		foreach ( var particles in effect.GetComponentsInChildren<ParticleEffect>( true ) )
		{
			particles.Tint = FLASH;
			particles.Brightness = FLASH_BRIGHTNESS;
		}

		foreach ( var tracer in effect.GetComponentsInChildren<TracerEffect>( true ) )
		{
			tracer.LineColor = new Gradient( tracer.LineColor.Colors.Select( frame => new Gradient.ColorFrame( frame.Time, (COLOUR * GLOW).WithAlpha( frame.Value.a ) ) ).ToArray() );
		}
	}
}
