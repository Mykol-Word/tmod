using System;
using Vector = System.Numerics.Vector3;

// gmod's util functions about models and what surfaces are made of
public static class ModelApi
{
	private const string DEFAULT = "default";
	private const int RAGDOLL_PARTS = 2;

	private static readonly string[] BAD_PARTS = ["_gestures", "_animations", "_postures", "_gst", "_pst", "_shd", "_ss", "_anm", ".bsp", "cs_fix"];

	// what surfaces are made of, with the letter gmod knows each by, how hard it is and what it sounds like
	private static readonly (string Name, char Letter, double Hardness, string Sound)[] SURFACES =
	{
		(DEFAULT, 'C', 1, "Default"),
		("concrete", 'C', 1, "Concrete"),
		("metal", 'M', 1, "SolidMetal"),
		("wood", 'W', 0.5, "Wood"),
		("dirt", 'D', 0, "Dirt"),
		("flesh", 'F', 0, "Flesh"),
		("plastic", 'L', 0.5, "Plastic_Box"),
		("glass", 'Y', 1, "Glass"),
		("grass", 'U', 0, "Grass"),
		("tile", 'T', 1, "Tile"),
		("sand", 'N', 0, "Sand"),
		("snow", 'J', 0, "Snow"),
		("slosh", 'S', 0, "Water"),
		("computer", 'P', 1, "Computer"),
		("metalgrate", 'G', 1, "MetalGrate"),
		("metalvent", 'V', 1, "MetalVent"),
		("foliage", 'O', 0, "Foliage"),
		("antlion", 'A', 0, "Flesh"),
		("alienflesh", 'H', 0, "Flesh")
	};

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		IModelInfo Find( LuaCall call )
		{
			return lua.World.FindModel( call.String( 1 ) );
		}

		api.Add( "util.GetSurfaceIndex", call => call.Return( Array.FindIndex( SURFACES, surface => surface.Name.Equals( call.String( 1 ), StringComparison.OrdinalIgnoreCase ) ) ) );
		api.Add( "util.GetSurfacePropName", call => call.Return( SURFACES.ElementAtOrDefault( call.Integer( 1 ) ).Name ?? "" ) );
		api.Add( "util.GetSurfaceData", call => call.Return( SURFACES.ElementAtOrDefault( call.Integer( 1 ) ) is { Name: not null } surface ? Describe( surface ) : LuaValue.Nil ) );
		api.Add( "util.IsValidModel", call => call.Return( IsAllowed( call.String( 1 ) ) && Find( call ) is not null ) );
		api.Add( "util.IsModelLoaded", call => call.Return( Find( call ) is not null ) );
		api.Add( "util.IsValidProp", call => call.Return( IsAllowed( call.String( 1 ) ) && Find( call ) is { } model && model.Details.Solids.Count < RAGDOLL_PARTS ) );
		api.Add( "util.IsValidRagdoll", call => call.Return( IsAllowed( call.String( 1 ) ) && Find( call ) is { } model && model.Details.Solids.Count >= RAGDOLL_PARTS ) );
		api.Add( "util.GetModelMeshes", call => ModelMeshes.Describe( lua, call ) );
		api.Add( "util.GetModelInfo", call => call.Return( Find( call ) is { } model ? Describe( call.String( 1 ), model ) : LuaValue.Nil ) );
	}

	// returns the number of what a surface is made of, by the letter gmod has for it
	public static int FindSurface( int letter )
	{
		return Math.Max( Array.FindIndex( SURFACES, 1, surface => surface.Letter == letter ), 0 );
	}

	// returns the name of the sound of a foot on a surface, by the letter gmod has for that
	public static string GetStepSound( int letter, string side )
	{
		return $"{SURFACES[FindSurface( letter )].Sound}.Step{side}";
	}

	private static bool IsAllowed( string model )
	{
		return model.StartsWith( "models", StringComparison.OrdinalIgnoreCase ) && !BAD_PARTS.Any( part => model.Contains( part, StringComparison.OrdinalIgnoreCase ) );
	}

	private static LuaTable Describe( (string Name, char Letter, double Hardness, string Sound) surface )
	{
		return new LuaTable
		{
			["name"] = surface.Name,
			["material"] = (int)surface.Letter,
			["hardnessFactor"] = surface.Hardness,
			["hardThreshold"] = 0.5,
			["hardVelocityThreshold"] = 500,
			["reflectivity"] = surface.Hardness * 0.66,
			["roughnessFactor"] = 1 - surface.Hardness * 0.5,
			["roughThreshold"] = 0.5,
			["jumpFactor"] = 1,
			["maxSpeedFactor"] = 1,
			["climbable"] = 0,
			["density"] = 2000,
			["dampening"] = 0,
			["elasticity"] = 0.25,
			["friction"] = 0.8,
			["thickness"] = 0,
			["breakSound"] = $"{surface.Sound}.Break",
			["bulletImpactSound"] = $"{surface.Sound}.BulletImpact",
			["impactHardSound"] = $"{surface.Sound}.ImpactHard",
			["impactSoftSound"] = $"{surface.Sound}.ImpactSoft",
			["rollingSound"] = $"{surface.Sound}.Rolling",
			["scrapeRoughSound"] = $"{surface.Sound}.ScrapeRough",
			["scrapeSmoothSound"] = $"{surface.Sound}.ScrapeSmooth",
			["stepLeftSound"] = $"{surface.Sound}.StepLeft",
			["stepRightSound"] = $"{surface.Sound}.StepRight"
		};
	}

	private static LuaTable Describe( string path, IModelInfo model )
	{
		return new LuaTable
		{
			["ModelName"] = path,
			["SkinCount"] = model.SkinCount,
			["BoneCount"] = model.Bones.Count,
			["MeshCount"] = Math.Max( model.BodyGroups.Count, 1 ),
			["MaterialCount"] = model.Details.Materials.Count,
			["SequenceCount"] = model.Sequences.Count,
			["AttachmentCount"] = model.Attachments.Count,
			["StaticProp"] = model.Bones.Count <= 1 && model.Sequences.Count <= 1,
			["Flags"] = 0,
			["KeyValues"] = "",
			["ModelKeyValues"] = ""
		};
	}
}
