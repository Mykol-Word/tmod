using System;
using Vector = System.Numerics.Vector3;

// a picture to put on a surface, by gmod's name for it or a material's path
public readonly record struct DecalRequest( string Name, Vector Position, Vector Normal, LuaEntity Entity )
{
	public Paint Colour { get; init; } = new( 255, 255, 255 );

	// how large it is, or 0 for as large as such pictures usually are
	public float Width { get; init; }
	public float Height { get; init; }

	// true if the map always had it, so nothing just hit the surface
	public bool IsPartOfMap { get; init; }
}

// gmod's functions that put pictures on surfaces
public static class DecalApi
{
	private const uint MASK_ANY = 0xFFFFFFFF;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;

		// returns one of the materials that go by a name, or the name if there are none
		string Pick( string name )
		{
			return lua.Decals.TryGetValue( name, out var materials ) ? materials[Random.Shared.Next( materials.Count )] : name;
		}

		api.Add( "game.AddDecal", call =>
		{
			var materials = new List<string>();

			if ( call[2].Table is { } list )
			{
				for ( var i = 1; i <= list.Length; i++ )
				{
					if ( list[i].String is { } name )
						materials.Add( name.Text );
				}
			}
			else
			{
				materials.Add( call.String( 2 ) );
			}

			if ( materials.Count > 0 )
				lua.Decals[call.String( 1 )] = materials;

			return call.Return();
		} );
		api.Add( "util.DecalMaterial", call => call.Return( Pick( call.String( 1 ) ) ) );
		api.Add( "util.Decal", call =>
		{
			var (start, end) = (call.Vector( 2 ), call.Vector( 3 ));
			var hit = lua.World.Trace( new TraceQuery( start, end, Vector.Zero, Vector.Zero, MASK_ANY, false, TraceApi.MakeFilter( lua, call[4], false ) ) );

			if ( hit.IsHit )
				lua.World.ShowDecal( new DecalRequest( Pick( call.String( 1 ) ), start + (end - start) * hit.Fraction, hit.Normal, lua.Entities.Find( hit.Entity ) ) );

			return call.Return();
		} );
		api.Add( "util.RemoveDecalsAt", call => call.Return( lua.World.RemoveDecals( call.Vector( 1 ), (float)call.Number( 2 ), call.Integer( 3, 0 ) ) ) );
		api.Add( "Entity:RemoveAllDecals", call =>
		{
			lua.World.RemoveDecals( call.Entity( 1 ) );
			return call.Return();
		} );
		api.Add( "util.DecalEx", call =>
		{
			var material = call.Object<LuaMaterial>( 1, "IMaterial" );
			var colour = call[5].Table is { } table ? SurfaceApi.ReadColour( table ) : new Paint( 255, 255, 255 );
			lua.World.ShowDecal( new DecalRequest( material.Name, call.Vector( 3 ), call.Vector( 4 ), call.Entity( 2 ) )
			{
				Colour = colour,
				Width = (material.Texture?.Width ?? 0) * GetScale( material ) * (float)call.Number( 6, 1 ),
				Height = (material.Texture?.Height ?? 0) * GetScale( material ) * (float)call.Number( 7, 1 )
			} );
			return call.Return();
		} );
	}

	// returns the materials of gmod's own decals by their names
	public static Dictionary<string, List<string>> ReadStock( string text )
	{
		return text.Split( '\n', StringSplitOptions.RemoveEmptyEntries )
			.Select( line => line.TrimEnd().Split( ' ' ) )
			.ToDictionary( parts => parts[0], parts => parts[1..].ToList(), StringComparer.OrdinalIgnoreCase );
	}

	private static float GetScale( LuaMaterial material )
	{
		return material.Values.GetValueOrDefault( "$decalscale" ).TryNumber( out var scale ) ? (float)scale : 1;
	}
}
