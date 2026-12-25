using System;
using Vector = System.Numerics.Vector3;

// runs what lua draws in the world, in gmod's order
public sealed class WorldPainter
{
	public const int HIDDEN = 32;
	private const int OPAQUE_GROUP = 7;
	private const int TRANSLUCENT_GROUP = 8;
	private const int BOTH_GROUPS = 9;
	private const int STUDIO_RENDER = 1;

	// how much further than its box something may draw
	private const float MIN_REACH = 256;

	private readonly ClientLua lua;
	private readonly List<LuaEntity> painters = new();
	private IStage stage;
	private Vector eyes;
	private Vector forward;

	public WorldPainter( ClientLua lua )
	{
		this.lua = lua;

		// gmod outlines entities with stencils, for which the game has a way of its own
		lua.Replace( "halo.Render", call => Outline( call.Table( 1 ) ) );
	}

	// draws a frame's world and what scripts put into it
	public void Draw( IStage stage )
	{
		painters.Clear();
		this.stage = stage;
		eyes = lua.World.Eyes.Position;
		forward = SourceMath.GetAxes( lua.World.Eyes.Angles ).Forward;

		foreach ( var entity in lua.Entities.All.ToList() )
		{
			if ( entity.ClassName != EffectApi.CLASS && IsPainted( entity ) && IsDrawn( entity ) )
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
		DrawWeapons( stage );
		lua.Effects.Draw();
		lua.Particles.Draw();
		lua.ParticleSystems.Draw();
		lua.EngineEntities.Draw( stage );
		lua.Beams.Draw();
		lua.Ropes.Draw();
		lua.Overlay.DrawWorld();
		lua.RunHook( "PostDrawTranslucentRenderables", false, false, false );
		lua.RunHook( "PreDrawEffects" );
		lua.RunHook( "PostDrawEffects" );
		DrawViewModel( stage );
		lua.Lights.Draw( stage );
	}

	// draws what scripts put on the sky, behind everything in the world
	public void DrawSky()
	{
		var has_room = lua.World.HasSkyRoom;

		if ( has_room && lua.RunHook( "PreDrawSkyBox" ).IsTrue )
			lua.Api.ReportMissing( "hiding the sky" );

		lua.RunHook( "PostDraw2DSkyBox" );

		if ( has_room )
			lua.RunHook( "PostDrawSkyBox" );
	}

	// outlines the entities of one of the halo library's requests
	private void Outline( LuaTable request )
	{
		if ( request["Ents"].Table is not { } entities || request["Color"].Table is not { } colour )
			return;

		var width = Math.Max( request["BlurX"].TryNumber( out var across ) ? across : 2, request["BlurY"].TryNumber( out var down ) ? down : 2 );
		var key = LuaValue.Nil;

		while ( entities.Next( ref key, out var value ) )
		{
			if ( value.Reference is LuaEntity { IsValid: true } entity && IsDrawn( entity ) )
				stage.OutlineModel( entity, SurfaceApi.ReadColour( colour ), (float)width, request["IgnoreZ"].IsTrue );
		}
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

	// lets weapons that have a way of their own draw what is seen of them in hands and on the ground
	private void DrawWeapons( IStage stage )
	{
		var usual = lua.CallLibrary( "weapons", "GetStored", "weapon_base" ).Table?["DrawWorldModel"].Function;

		foreach ( var weapon in painters.Where( entity => entity.Kind == "Weapon" && entity.IsValid ) )
		{
			if ( weapon.Table["DrawWorldModel"].Function is not { } function || function == usual || !IsSeenHeld( weapon ) )
				continue;

			stage.HideModel( weapon );
			lua.Call( weapon.Table["DrawWorldModel"], weapon, STUDIO_RENDER );
		}
	}

	// returns true if a weapon is on the ground, or in the hand it is used with of someone who is seen
	private bool IsSeenHeld( LuaEntity weapon )
	{
		var owner = EntityApi.GetHandle( lua, weapon, "m_hOwner" );
		return !EntityApi.IsUndrawn( weapon ) && (!owner.IsValid || EntityApi.GetHandle( lua, owner, "m_hActiveWeapon" ) == weapon && (owner != lua.LocalPlayer || lua.World.IsPlayerShown));
	}

	// draws the player's own weapon the way scripts want
	private void DrawViewModel( IStage stage )
	{
		var view = SequenceApi.GetViewModel( lua );
		lua.RunHook( "PreDrawViewModels" );

		if ( !view.IsValid || lua.World.IsPlayerShown || lua.World.HidesViewModel )
			return;

		var player = lua.Viewer;
		var weapon = EntityApi.GetHandle( lua, player, "m_hActiveWeapon" );
		stage.HideModel( view );

		if ( lua.Weapon.Call( "ShouldDrawViewModel" ) is not { IsNil: false, IsTrue: false } && !lua.RunHook( "PreDrawViewModel", view, player, weapon, STUDIO_RENDER ).IsTrue )
			lua.Stage.DrawModel( view );

		lua.Weapon.Call( "ViewModelDrawn", view );
		lua.RunHook( "PostDrawViewModel", view, player, weapon, STUDIO_RENDER );
	}

	// returns true if scripts have a say in how an entity is drawn, which the game does for the rest
	private static bool IsPainted( LuaEntity entity )
	{
		return entity.Source is null || entity.Kind is "Player" or "Weapon" || DrawsItself( entity );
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

		var (mins, maxs) = entity.RenderBounds ?? EntityApi.GetBounds( lua, entity );
		var reach = MathF.Max( mins.Length(), maxs.Length() ) + MIN_REACH;
		return Vector.Dot( lua.GetPlace( entity ).Position - eyes, forward ) > -reach;
	}
}
