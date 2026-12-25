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

	// shows this frame's fog
	public void Update()
	{
		var sent = ReadSent();
		fog = sent ?? new WorldFog( Vector.One, 0, 0, 1 );
		mode = sent is null ? NONE : LINEAR;

		if ( lua.RunHook( "SetupWorldFog" ).IsTrue )
			lua.World.SetFog( mode == NONE ? null : fog );
		else
			lua.World.SetFog( sent );
	}

	// returns the fog the server has for the player, or null if there is none
	private WorldFog? ReadSent()
	{
		if ( lua.Entities.FindHandle( lua.Client.Player.GetInt( "m_PlayerFog.m_hCtrl" ) ) is not { Source: { } source } || source.GetInt( "m_fog.enable" ) == 0 )
			return null;

		var colour = source.GetInt( "m_fog.colorPrimary" );
		return new WorldFog( new Vector( colour & 0xFF, colour >> 8 & 0xFF, colour >> 16 & 0xFF ) / FULL, source.GetFloat( "m_fog.start" ), source.GetFloat( "m_fog.end" ), Math.Clamp( source.GetFloat( "m_fog.maxdensity" ), 0, 1 ) );
	}
}
