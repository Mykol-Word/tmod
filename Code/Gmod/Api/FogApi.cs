using System;
using Vector = System.Numerics.Vector3;

// air that hides what is far away, with its colour where 1 is white and how much it hides at most from 0 to 1
public readonly record struct WorldFog( Vector Colour, float Start, float End, float Density );

// gmod's fog: what the map or server has, and what scripts make of it
public sealed class FogApi
{
	private const int NONE = 0;
	private const int LINEAR = 1;
	private const float FULL = 255;

	private readonly ClientLua lua;
	private WorldFog fog;
	private int mode;
	private float lowest;

	public FogApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;

		void Add( string name, Action<LuaCall> action )
		{
			api.Add( $"render.{name}", call =>
			{
				action( call );
				return call.Return();
			} );
		}

		Add( "FogMode", call => mode = call.Integer( 1 ) );
		Add( "FogStart", call => fog = fog with { Start = (float)call.Number( 1 ) } );
		Add( "FogEnd", call => fog = fog with { End = (float)call.Number( 1 ) } );
		Add( "FogMaxDensity", call => fog = fog with { Density = Math.Clamp( (float)call.Number( 1 ), 0, 1 ) } );
		Add( "FogColor", call =>
		{
			var colour = SurfaceApi.ReadColour( call, 1 );
			fog = fog with { Colour = new Vector( colour.Red, colour.Green, colour.Blue ) / FULL };
		} );
		Add( "SetFogZ", call => lowest = (float)call.Number( 1 ) );
		api.Add( "render.GetFogMode", call => call.Return( mode ) );
		api.Add( "render.GetFogMaxDensity", call => call.Return( fog.Density ) );
		api.Add( "render.GetFogDistances", call => call.Return( fog.Start, fog.End, lowest ) );
		api.Add( "render.GetFogColor", call => call.Return( fog.Colour.X * FULL, fog.Colour.Y * FULL, fog.Colour.Z * FULL ) );
	}

	// shows this frame's fog, and that of the miniature room around the map
	public void Update()
	{
		var player = lua.Client.Player;
		lua.World.SetFog( Choose( Read( lua.Entities.FindHandle( player.GetInt( "m_PlayerFog.m_hCtrl" ) ).Source, "m_fog" ), "SetupWorldFog" ) );

		// scripts are told how small the room is and make distances as small, while it is shown at its real size
		var scale = 1f / Math.Max( 1, player.GetInt( "m_skybox3d.scale" ) );
		var sent = Read( player, "m_skybox3d.fog" );
		var chosen = Choose( sent is { } air ? air with { Start = air.Start * scale, End = air.End * scale } : null, "SetupSkyboxFog", scale );
		lua.World.SetSkyFog( chosen is { } small ? small with { Start = small.Start / scale, End = small.End / scale } : null );
	}

	// returns what a hook makes of fog, where null is none
	private WorldFog? Choose( WorldFog? sent, string hook, params LuaValue[] arguments )
	{
		fog = sent ?? new WorldFog( Vector.One, 0, 0, 1 );
		mode = sent is null ? NONE : LINEAR;

		if ( !lua.RunHook( hook, arguments ).IsTrue )
			return sent;

		return mode == NONE ? null : fog;
	}

	// returns the fog an entity has under a name, or null if there is none
	private static WorldFog? Read( Entity source, string name )
	{
		if ( source is null || source.GetInt( $"{name}.enable" ) == 0 )
			return null;

		var colour = source.GetInt( $"{name}.colorPrimary" );
		return new WorldFog( new Vector( colour & 0xFF, colour >> 8 & 0xFF, colour >> 16 & 0xFF ) / FULL, source.GetFloat( $"{name}.start" ), source.GetFloat( $"{name}.end" ), Math.Clamp( source.GetFloat( $"{name}.maxdensity" ), 0, 1 ) );
	}
}
