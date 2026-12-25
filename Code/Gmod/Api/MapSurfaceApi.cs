using System;

// a flat side of the map or of one of its moving parts, as lua knows it
public sealed class LuaMapSurface : LuaUserdata
{
	public BspFace Face { get; init; }

	public override string Kind => "SurfaceInfo";
}

// gmod's functions about the sides the map and its moving parts are made of
public static class MapSurfaceApi
{
	private const int ID = 45;
	private const int WATER = 0x8;
	private const int SKY = 0x2 | 0x4;
	private const int NO_DRAW = 0x80;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var known = new Dictionary<int, List<BspFace>>();
		api.AddClass( "SurfaceInfo", ID );

		// returns the sides of an entity, or null if it is not made of any
		List<BspFace> GetFaces( LuaCall call )
		{
			var entity = call.Entity( 1 );
			var model = entity.Index == 0 ? 0 : FindModel( lua.GetModel( entity ) );

			if ( model < 0 )
				return null;

			if ( !known.TryGetValue( model, out var faces ) && (faces = lua.World.GetMapFaces( model )).Count > 0 )
				known[model] = faces;

			return faces;
		}

		List<BspFace> GetPlanes( LuaCall call )
		{
			return GetFaces( call )?.Where( face => (face.Cover.Flags & NO_DRAW) == 0 ).ToList() ?? [];
		}

		api.Add( "Entity:GetBrushSurfaces", call =>
		{
			if ( GetFaces( call ) is not { } faces )
				return call.Return( LuaValue.Nil );

			var list = new LuaTable();

			foreach ( var face in faces )
			{
				list.Add( new LuaMapSurface { Face = face, Meta = api.GetClass( "SurfaceInfo" ) } );
			}

			return call.Return( list );
		} );
		api.Add( "Entity:GetBrushPlaneCount", call => call.Return( GetPlanes( call ).Count ) );
		api.Add( "Entity:GetBrushPlane", call =>
		{
			if ( GetPlanes( call ).ElementAtOrDefault( call.Integer( 2 ) ) is not { } face )
				return call.Return();

			return call.Return( VectorApi.Make( api, face.Corners.Count > 0 ? face.Corners[0] : face.Normal * face.Distance ), VectorApi.Make( api, face.Normal ), face.Distance );
		} );

		void AddGet( string name, Func<BspFace, LuaValue> get )
		{
			api.Add( $"SurfaceInfo:{name}", call => call.Return( get( call.Object<LuaMapSurface>( 1, "SurfaceInfo" ).Face ) ) );
		}

		AddGet( "GetMaterial", face => lua.Materials.Find( face.Cover.Material ) );
		AddGet( "GetVertices", face =>
		{
			var list = new LuaTable();

			foreach ( var corner in face.Corners )
			{
				list.Add( VectorApi.Make( api, corner ) );
			}

			return list;
		} );
		AddGet( "IsNoDraw", face => (face.Cover.Flags & NO_DRAW) != 0 );
		AddGet( "IsSky", face => (face.Cover.Flags & SKY) != 0 );
		AddGet( "IsWater", face => (face.Cover.Flags & WATER) != 0 );
	}

	// returns the number of one of the map's own models, or -1 for any other
	private static int FindModel( string path )
	{
		return path.StartsWith( '*' ) && int.TryParse( path.AsSpan( 1 ), out var number ) ? number : -1;
	}
}
