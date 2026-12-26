using System;
using Vector = System.Numerics.Vector3;

// gmod's util functions about models and what surfaces are made of
public static class ModelApi
{
	private const int RAGDOLL_PARTS = 2;

	private static readonly string[] BAD_PARTS = ["_gestures", "_animations", "_postures", "_gst", "_pst", "_shd", "_ss", "_anm", ".bsp", "cs_fix"];

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		IModelInfo Find( LuaCall call )
		{
			return lua.World.FindModel( call.String( 1 ) );
		}

		api.Add( "util.GetSurfaceIndex", call => call.Return( lua.Surfaces.Find( call.String( 1 ) )?.Index ?? -1 ) );
		api.Add( "util.GetSurfacePropName", call => call.Return( lua.Surfaces[call.Integer( 1 )]?.Name ?? "" ) );
		api.Add( "util.GetSurfaceData", call => call.Return( lua.Surfaces[call.Integer( 1 )] is { } surface ? Describe( surface ) : LuaValue.Nil ) );
		api.Add( "util.IsValidModel", call => call.Return( IsAllowed( call.String( 1 ) ) && Find( call ) is not null ) );
		api.Add( "util.IsModelLoaded", call => call.Return( Find( call ) is not null ) );
		api.Add( "util.IsValidProp", call => call.Return( IsAllowed( call.String( 1 ) ) && Find( call ) is { } model && model.Details.Solids.Count < RAGDOLL_PARTS ) );
		api.Add( "util.IsValidRagdoll", call => call.Return( IsAllowed( call.String( 1 ) ) && Find( call ) is { } model && model.Details.Solids.Count >= RAGDOLL_PARTS ) );
		api.Add( "util.GetModelMeshes", call => ModelMeshes.Describe( lua, call ) );
		api.Add( "util.GetModelInfo", call => call.Return( Find( call ) is { } model ? Describe( call.String( 1 ), model ) : LuaValue.Nil ) );
	}

	private static bool IsAllowed( string model )
	{
		return model.StartsWith( "models", StringComparison.OrdinalIgnoreCase ) && !BAD_PARTS.Any( part => model.Contains( part, StringComparison.OrdinalIgnoreCase ) );
	}

	private static LuaTable Describe( SurfaceKind surface )
	{
		var table = new LuaTable();

		foreach ( var (key, value) in surface.Facts )
		{
			table[key] = LuaNumber.TryParse( value, out var number ) ? number : value;
		}

		return table;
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
