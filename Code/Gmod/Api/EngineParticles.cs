using System;
using Vector = System.Numerics.Vector3;

// which particle systems the engine itself starts for its effects and fires
public static class EngineParticles
{
	public const string BURNING = "burning_character";

	private const float FIRE_STEP = 36;
	private const int HAS_SMOKE = 2;
	private const int IN_SLIME = 1;

	// by the number of the blood's colour
	private static readonly string[] BLOOD = ["blood_impact_red_01", "blood_impact_yellow_01", "blood_impact_green_01", null, "blood_impact_antlion_01", "blood_impact_zombie_01", "blood_impact_antlion_worker_01"];
	private static readonly string[] FIRES = ["env_fire_tiny", "env_fire_small", "env_fire_medium", "env_fire_large"];

	// returns the system and direction an effect is shown with, or null if it is not made of one
	public static EffectRequest? Find( in EffectRequest request )
	{
		var name = request.Name.ToLowerInvariant() switch
		{
			"bloodimpact" => BLOOD.ElementAtOrDefault( request.Colour ),
			"watersplash" or "gunshotsplash" => $"{((request.Flags & IN_SLIME) != 0 ? "slime" : "water")}_splash_0{(request.Scale < 2 ? 1 : request.Scale < 4 ? 2 : 3)}",
			_ => null
		};

		if ( name is null )
			return null;

		var way = request.Name.Equals( "bloodimpact", StringComparison.OrdinalIgnoreCase ) ? -request.Normal : Vector.UnitZ;
		return request with { Name = name, Angles = SourceMath.GetAngles( way ), DamageType = 0, Entity = null };
	}

	// returns the system of a fire by its size and flags
	public static string FindFire( float size, int flags )
	{
		var name = FIRES[(int)Math.Clamp( size / FIRE_STEP, 0, FIRES.Length - 1 )];
		return (flags & HAS_SMOKE) != 0 ? $"{name}_smoke" : name;
	}
}
