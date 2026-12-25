using System;
using Sandbox;
using Sandbox.UI;

// what clicking on something in the spawn menu does
public static class SpawnItemMenu
{
	private const string ANY_WEAPON = "gmod_npcweapon";

	private static ClientLua Lua => ServerSession.Lua.Lua;

	// spawns an item at what the player looks at, or gives it to them
	public static void Spawn( SpawnItem item )
	{
		if ( item.IsLocal )
		{
			RunLocally( item.Command, item.Class );
			return;
		}

		var weapon = item.Creator == SpawnList.NPCS.Creator ? Lua.CallGlobal( "GetConVarString", ANY_WEAPON ).String?.Text : null;

		if ( string.IsNullOrEmpty( weapon ) )
			weapon = Game.Random.FromList( item.Weapons );

		ServerSession.Run( string.IsNullOrEmpty( weapon ) ? item.Command : $"{item.Command} {weapon}" );
	}

	// spawns a weapon on the ground, for a click with the middle button
	public static void Drop( SpawnItem item )
	{
		if ( item.Creator == SpawnList.WEAPONS.Creator )
			ServerSession.Run( $"gm_spawnswep {item.Class}" );
	}

	// opens what else can be done with an item under the mouse
	public static void Open( Panel source, SpawnItem item )
	{
		var menu = new Menu();

		if ( item.IsLocal )
		{
			menu.AddOption( Lua.ReadText( "#spawnmenu.menu.delete" ), "delete", () => DeleteDupe( item ) );
			menu.Open( source, Popup.PositionMode.UnderMouse );
			return;
		}

		menu.AddOption( Lua.ReadText( "#spawnmenu.menu.copy" ), "content_copy", () => Clipboard.SetText( item.Class ) );
		menu.AddOption( Lua.ReadText( "#spawnmenu.menu.spawn_with_toolgun" ), "construction", () => PutInToolGun( item ) );
		var weapons = SpawnList.ReadNpcWeapons( Lua );

		if ( item.Weapons.Count > 0 )
			AddWeapons( menu.AddMenu( Lua.ReadText( "#spawnmenu.menu.spawn_with_weapon" ), "colorize" ), item, weapons );

		if ( item.Creator == SpawnList.WEAPONS.Creator && weapons.Any( weapon => weapon.Class == item.Class ) )
			menu.AddOption( Lua.ReadText( "#spawnmenu.menu.use_as_npc_gun" ), "person", () => RunLocally( ANY_WEAPON, item.Class ) );

		menu.Open( source, Popup.PositionMode.UnderMouse );
	}

	private static void DeleteDupe( SpawnItem item )
	{
		CreationApi.DeleteDupe( Lua, item.Class );
		ServerSession.Lua.ShowDupes();
	}

	private static void AddWeapons( Menu menu, SpawnItem item, List<(string Title, string Class)> weapons )
	{
		menu.AddOption( Lua.ReadText( "#menubar.npcs.noweapon" ), "close", () => ServerSession.Run( $"{item.Command} none" ) );
		menu.AddSeparator();

		foreach ( var (title, name) in weapons )
		{
			menu.AddOption( title, () => ServerSession.Run( $"{item.Command} {name}" ) );
		}
	}

	private static void PutInToolGun( SpawnItem item )
	{
		RunLocally( "gmod_tool", "creator" );
		RunLocally( "creator_type", item.Creator.ToString() );
		RunLocally( "creator_name", item.Class );
		RunLocally( "creator_override", "" );
	}

	// runs a command that scripts here may handle
	private static void RunLocally( string command, string argument )
	{
		Lua.CallGlobal( "RunConsoleCommand", command, argument );
	}
}
