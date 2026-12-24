using System;
using Vector = System.Numerics.Vector3;

// runs what lua draws in the world, in gmod's order
public sealed class WorldPainter
{
	private const int HIDDEN = 32;
	private const int OPAQUE_GROUP = 7;
	private const int TRANSLUCENT_GROUP = 8;
	private const int BOTH_GROUPS = 9;
	private const int STUDIO_RENDER = 1;

	// how much further than its box something may draw
	private const float MIN_REACH = 256;

	private readonly ClientLua lua;
	private readonly List<LuaEntity> painters = new();

	public WorldPainter( ClientLua lua )
	{
		this.lua = lua;
	}

	// draws a frame's world and what scripts put into it
	public void Draw( IStage stage )
	{
		painters.Clear();

		foreach ( var entity in lua.Entities.All.ToList() )
		{
			if ( IsDrawn( entity ) )
				painters.Add( entity );
		}

		// what draws itself is seen only when it asks for its model
		foreach ( var entity in painters.Where( DrawsItself ) )
		{
			stage.HideModel( entity );
		}

		lua.RunHook( "PreDrawOpaqueRenderables", false, false, false );
		DrawEntities( false );
		lua.RunHook( "PostDrawOpaqueRenderables", false, false, false );
		lua.RunHook( "PreDrawTranslucentRenderables", false, false, false );
		DrawEntities( true );
		DrawPlayers( stage );
		lua.RunHook( "PostDrawTranslucentRenderables", false, false, false );
		lua.RunHook( "PreDrawEffects" );
		lua.RunHook( "PreDrawHalos" );
		lua.RunHook( "PostDrawEffects" );
	}

	private void DrawEntities( bool is_translucent )
	{
		foreach ( var entity in painters )
		{
			// an earlier one may have removed it
			if ( !entity.IsValid )
				continue;

			if ( !DrawsItself( entity ) )
			{
				if ( entity.Source is null && !is_translucent )
					lua.Stage.DrawModel( entity );

				continue;
			}

			var group = entity.Table["RenderGroup"].TryNumber( out var number ) ? (int)number : (int)EntityApi.GetNumber( entity, "render_group", true, OPAQUE_GROUP );

			if ( group != BOTH_GROUPS && group == TRANSLUCENT_GROUP != is_translucent )
				continue;

			if ( entity.Table["RenderOverride"] is { IsNil: false } own )
				lua.Call( own, entity, STUDIO_RENDER );
			else
				lua.Entities.CallScript( entity, is_translucent && !entity.Table["DrawTranslucent"].IsNil ? "DrawTranslucent" : "Draw", STUDIO_RENDER );
		}
	}

	private void DrawPlayers( IStage stage )
	{
		foreach ( var player in painters.Where( entity => entity.Kind == "Player" && entity.IsValid ) )
		{
			if ( player == lua.LocalPlayer && !lua.World.IsPlayerShown )
				continue;

			if ( lua.RunHook( "PrePlayerDraw", player, STUDIO_RENDER ).IsTrue )
				stage.HideModel( player );
			else
				lua.RunHook( "PostPlayerDraw", player, STUDIO_RENDER );
		}
	}

	private static bool DrawsItself( LuaEntity entity )
	{
		return entity.Kind is "Entity" or "NPC" or "CSEnt" && !entity.Table["Draw"].IsNil || !entity.Table["RenderOverride"].IsNil;
	}

	// returns true if an entity is there, not hidden, and not behind the player
	private bool IsDrawn( LuaEntity entity )
	{
		if ( entity.IsHidden || entity.Source is { IsVisible: false } || ((long)EntityApi.GetNumber( entity, "m_fEffects" ) & HIDDEN) != 0 )
			return false;

		var (mins, maxs) = EntityApi.GetBounds( lua, entity );
		var (position, _, _) = lua.World.Eyes;
		var forward = SourceMath.GetAxes( lua.World.Eyes.Angles ).Forward;
		var reach = MathF.Max( mins.Length(), maxs.Length() ) + MIN_REACH;
		return Vector.Dot( lua.GetPlace( entity ).Position - position, forward ) > -reach;
	}
}
