using System;
using Vector = System.Numerics.Vector3;

// gmod's functions that ask what is between two points
public static class TraceApi
{
	private const uint MASK_SOLID = 0x200400B;
	private const int SURFACE_SKY = 4;
	private const int SURFACE_NODRAW = 128;
	private const int STUDIO_MATERIAL = 80;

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
		var hit = lua.World.Trace( new TraceQuery( start, end, mins, maxs, mask, trace["ignoreworld"].IsTrue, MakeFilter( lua, trace ) ) );
		var result = trace["output"].Table ?? new LuaTable();
		Write( lua, result, start, end, hit );
		return call.Return( result );
	}

	// returns what tells whether a trace stops at an entity
	private static Func<Entity, bool> MakeFilter( ClientLua lua, LuaTable trace )
	{
		var filter = trace["filter"];

		if ( filter.Reference is LuaEntity only )
			return entity => entity != only.Source;

		if ( filter.Function is { } function )
			return entity => lua.Call( function, lua.Entities.Find( entity ) ).IsTrue;

		if ( filter.Table is not { } list )
			return _ => true;

		var skipped = new HashSet<Entity>();
		var classes = new HashSet<string>();
		var key = LuaValue.Nil;

		while ( list.Next( ref key, out var value ) )
		{
			if ( value.Reference is LuaEntity { Source: { } source } )
				skipped.Add( source );
			else if ( value.String is { } name )
				classes.Add( name.Text );
		}

		var is_whitelist = trace["whitelist"].IsTrue;
		return entity => (skipped.Contains( entity ) || classes.Count > 0 && classes.Contains( lua.Entities.Find( entity ).ClassName )) == is_whitelist;
	}

	private static void Write( ClientLua lua, LuaTable result, Vector start, Vector end, TraceHit hit )
	{
		var api = lua.Api;
		var is_world = hit is { IsHit: true, Entity: null };
		result["Entity"] = is_world ? lua.Entities.FindIndex( 0 ) : lua.Entities.Find( hit.Entity );
		result["Fraction"] = hit.Fraction;
		result["FractionLeftSolid"] = 0;
		result["Hit"] = hit.IsHit;
		result["HitBox"] = 0;
		result["HitGroup"] = hit.Entity?.Class.FindSlot( "m_angEyeAngles[0]" ) >= 0 ? 1 : 0;
		result["HitNoDraw"] = (hit.SurfaceFlags & SURFACE_NODRAW) != 0;
		result["HitNonWorld"] = hit.Entity is not null;
		result["HitNormal"] = VectorApi.Make( api, hit.Normal );
		result["HitPos"] = VectorApi.Make( api, start + (end - start) * hit.Fraction );
		result["HitSky"] = (hit.SurfaceFlags & SURFACE_SKY) != 0;
		result["HitTexture"] = hit.Texture is { Length: > 0 } texture ? texture : hit.Entity is null ? "** empty **" : "**studio**";
		result["HitWorld"] = is_world;
		result["MatType"] = hit.IsHit ? hit.Material == 0 ? STUDIO_MATERIAL : hit.Material : LuaValue.Nil;
		result["Normal"] = VectorApi.Make( api, SourceMath.Normalize( end - start ) );
		result["PhysicsBone"] = 0;
		result["StartPos"] = VectorApi.Make( api, start );
		result["SurfaceProps"] = 0;
		result["StartSolid"] = hit.StartsSolid;
		result["AllSolid"] = hit.StartsSolid && hit.Fraction == 0;
		result["SurfaceFlags"] = hit.SurfaceFlags;
		result["DispFlags"] = 0;
		result["Contents"] = hit.Contents;
	}
}
