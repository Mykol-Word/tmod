using System;
using Vector = System.Numerics.Vector3;

// gmod's functions that ask what is between two points
public static class TraceApi
{
	// the bones in the middle of each part of a person that can be hit, with gmod's number for the part
	private static readonly (string Bone, int Group)[] HIT_GROUPS = [("Head1", 1), ("Spine2", 2), ("Spine4", 2), ("Spine", 3), ("Pelvis", 3), ("L_UpperArm", 4), ("L_Forearm", 4), ("L_Hand", 4), ("R_UpperArm", 5), ("R_Forearm", 5), ("R_Hand", 5), ("L_Thigh", 6), ("L_Calf", 6), ("L_Foot", 6), ("R_Thigh", 7), ("R_Calf", 7), ("R_Foot", 7)];

	private const uint MASK_SOLID = 0x200400B;
	private const int SURFACE_SKY = 4;
	private const int SURFACE_NODRAW = 128;
	private const int STUDIO_MATERIAL = 80;
	private const int TERRAIN_SURFACE = 1;

	// how many things a trace says about what it found
	private const int RESULT_SIZE = 24;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		api.Add( "util.TraceLine", call => Trace( lua, call, call.Table( 1 ), Vector.Zero, Vector.Zero ) );
		api.Add( "util.TraceHull", call =>
		{
			var trace = call.Table( 1 );
			return Trace( lua, call, trace, ReadVector( trace, "mins" ), ReadVector( trace, "maxs" ) );
		} );

		foreach ( var name in new[] { "TraceEntity", "TraceEntityHull" } )
		{
			api.Add( $"util.{name}", call =>
			{
				var (mins, maxs) = EntityApi.GetBounds( lua, call.Entity( 2 ) );
				return Trace( lua, call, call.Table( 1 ), mins, maxs );
			} );
		}

		api.Add( "util.PointContents", call => call.Return( lua.World.GetContents( call.Vector( 1 ) ) ) );
		api.Add( "Entity:IsLineOfSightClear", call =>
		{
			var end = call[2].Reference is LuaVector point ? point.Value : lua.GetEyes( call.Entity( 2 ) ).Position;
			var self = call.Entity( 1 );
			return call.Return( lua.World.Trace( new TraceQuery( lua.GetEyes( self ).Position, end, Vector.Zero, Vector.Zero, MASK_SOLID, false, entity => entity != self.Source ) ).Fraction == 1 );
		} );
	}

	private static Vector ReadVector( LuaTable table, string key )
	{
		return table[key].Reference is LuaVector vector ? vector.Value : Vector.Zero;
	}

	private static int Trace( ClientLua lua, LuaCall call, LuaTable trace, Vector mins, Vector maxs )
	{
		var start = ReadVector( trace, "start" );
		var end = ReadVector( trace, "endpos" );
		var mask = trace["mask"].TryNumber( out var number ) ? (uint)(long)number : MASK_SOLID;
		var hit = lua.World.Trace( new TraceQuery( start, end, mins, maxs, mask, trace["ignoreworld"].IsTrue, MakeFilter( lua, trace["filter"], trace["whitelist"].IsTrue ) ) );
		return call.Return( Describe( lua, start, end, hit, trace["output"].Table ) );
	}

	// returns what tells whether a trace stops at an entity
	public static Func<Entity, bool> MakeFilter( ClientLua lua, LuaValue filter, bool is_whitelist )
	{
		if ( filter.Reference is LuaEntity only )
			return entity => entity != only.Source;

		if ( filter.Function is { } function )
			return entity => lua.Call( function, lua.Entities.Find( entity ) ).IsTrue;

		if ( filter.Table is not { } list )
			return _ => true;

		return entity => IsListed( lua, list, entity ) == is_whitelist;
	}

	// returns true if a list of entities and classes has an entity in it
	private static bool IsListed( ClientLua lua, LuaTable list, Entity entity )
	{
		var key = LuaValue.Nil;

		while ( list.Next( ref key, out var value ) )
		{
			if ( value.Reference is LuaEntity listed ? listed.Source == entity : value.String?.Text == lua.Entities.Find( entity ).ClassName )
				return true;
		}

		return false;
	}

	// returns gmod's number for the part of a person that is closest to a point, or 0 if that is not known
	private static int FindHitGroup( ClientLua lua, LuaEntity person, Vector point )
	{
		var nearest = 0;
		var least = float.MaxValue;

		foreach ( var (bone, group) in HIT_GROUPS )
		{
			if ( lua.World.GetBone( person, $"ValveBiped.Bip01_{bone}" ) is not { } place || Vector.Distance( place.Position, point ) is var distance && distance >= least )
				continue;

			least = distance;
			nearest = group;
		}

		return nearest;
	}

	// returns what a trace found as the table lua reads it from, which can be one it has
	public static LuaTable Describe( ClientLua lua, Vector start, Vector end, in TraceHit hit, LuaTable output = null )
	{
		var result = output ?? new LuaTable( 0, RESULT_SIZE );
		var api = lua.Api;
		var surface = lua.Surfaces.Find( hit.Surface );
		var is_world = hit is { IsHit: true, Entity: null };
		result["Entity"] = is_world ? lua.Entities.FindIndex( 0 ) : lua.Entities.Find( hit.Entity );
		result["Fraction"] = hit.Fraction;
		result["FractionLeftSolid"] = 0;
		result["Hit"] = hit.IsHit;
		result["HitBox"] = 0;
		result["HitGroup"] = hit.Entity?.Class.FindSlot( "m_angEyeAngles[0]" ) >= 0 ? FindHitGroup( lua, lua.Entities.Find( hit.Entity ), start + (end - start) * hit.Fraction ) : 0;
		result["HitNoDraw"] = (hit.SurfaceFlags & SURFACE_NODRAW) != 0;
		result["HitNonWorld"] = hit.Entity is not null;
		result["HitNormal"] = VectorApi.Make( api, hit.Normal );
		result["HitPos"] = VectorApi.Make( api, start + (end - start) * hit.Fraction );
		result["HitSky"] = (hit.SurfaceFlags & SURFACE_SKY) != 0;
		result["HitTexture"] = hit.Texture is { Length: > 0 } texture ? texture : hit.Entity is null ? "** empty **" : "**studio**";
		result["HitWorld"] = is_world;
		result["MatType"] = hit.IsHit ? surface?.Letter ?? STUDIO_MATERIAL : LuaValue.Nil;
		result["Normal"] = VectorApi.Make( api, SourceMath.Normalize( end - start ) );
		result["PhysicsBone"] = 0;
		result["StartPos"] = VectorApi.Make( api, start );
		result["SurfaceProps"] = surface?.Index ?? 0;
		result["StartSolid"] = hit.StartsSolid;
		result["AllSolid"] = hit.StartsSolid && hit.Fraction == 0;
		result["SurfaceFlags"] = hit.SurfaceFlags;
		result["DispFlags"] = hit.Texture == TraceHit.TERRAIN ? TERRAIN_SURFACE : 0;
		result["Contents"] = hit.Contents;
		return result;
	}
}
