using System;
using Sandbox;
using Sandbox.UI;

// a tab of the spawn menu that sorts what the server offers by category
public abstract class ItemsPage : BaseSpawnMenu
{
	protected abstract string Glyph { get; }

	// returns everything the tab offers
	protected abstract List<SpawnItem> GetItems();

	// returns the game's own picture for an item, or null if it has none
	protected virtual string GetIcon( SpawnItem item )
	{
		return null;
	}

	// returns the picture scripts give an item or one of its model, or null if the game's own is better
	protected virtual Texture GetPicture( SpawnItem item )
	{
		return ServerSession.Lua.FindPicture( item, GetIcon( item ) is null );
	}

	// lists a sidebar entry for everything and one for each category
	protected override void Rebuild()
	{
		var items = GetItems();
		AddOption( "apps", "#spawnmenu.entity.all", () => MakeGrid( items, items ) );

		foreach ( var category in items.GroupBy( item => item.Category ).OrderBy( group => group.Key ) )
		{
			var option = AddOption( "category", category.Key, () => MakeGrid( category.ToList(), items ) );
			option.Tokenize = false;
		}
	}

	// returns a grid of items, whose search covers more than it shows
	protected SpawnGrid MakeGrid( List<SpawnItem> items, List<SpawnItem> searched )
	{
		return new SpawnGrid { Items = items, Searched = searched, GetIcon = GetIcon, GetPicture = GetPicture, Glyph = Glyph };
	}
}

[Title( "#spawnmenu.tab.spawnlists" ), Order( 0 ), Icon( "view_list" )]
public sealed class PropsPage : ItemsPage
{
	private const string FIRST_LIST = "Construction Props";

	protected override string Glyph => "deployed_code";

	// returns every prop on every list once
	protected override List<SpawnItem> GetItems()
	{
		return PropList.LoadAll().SelectMany( MakeItems ).DistinctBy( item => item.Command ).ToList();
	}

	protected override string GetIcon( SpawnItem item )
	{
		return !ServerSession.Player.World.Content.Models.Has( item.Model ) && StandInProps.FindModel( item.Model ) is { } path ? $"thumb:{path}" : null;
	}

	// lists a sidebar entry for each list, with its groups as headings
	protected override void Rebuild()
	{
		var all = GetItems();
		var tops = new Dictionary<string, SpawnMenuOption>();

		foreach ( var list in PropList.LoadAll() )
		{
			var option = AddOption( list.Parent is null ? null : tops[list.Parent], new SpawnMenuOption
			{
				Icon = list.Icon,
				Name = list.Title,
				Key = $"{list.Parent}/{list.Title}",
				Tokenize = false,
				PanelCreator = () => MakeGrid( MakeItems( list ).ToList(), all )
			} );

			if ( list.Parent is null )
				tops[list.Title] = option;

			if ( list.Title == FIRST_LIST )
				SwitchOptionWhenReady( option );
		}

		AddLists( "#spawnmenu.category.addon_spawnlists", PropList.ReadScripted( ServerSession.Lua.Lua ), all );
		AddLists( "#spawnmenu.category.addons", PropList.ReadAddons( ServerSession.Lua.Lua.Files ), all );
	}

	// lists the props that a server brings under a header
	private void AddLists( string title, List<PropList> lists, List<SpawnItem> all )
	{
		if ( lists.Count == 0 )
			return;

		AddHeader( ServerSession.Lua.Lua.ReadText( title ) );

		foreach ( var list in lists )
		{
			AddOption( "extension", list.Title, () => MakeGrid( MakeItems( list ).ToList(), all ) ).Tokenize = false;
		}
	}

	// returns the props on a list
	private static IEnumerable<SpawnItem> MakeItems( PropList list )
	{
		return list.Groups.SelectMany( group => group.Models.Select( model => new SpawnItem( System.IO.Path.GetFileNameWithoutExtension( model ), $"gm_spawn {model}", group.Title ) { Class = model, Model = model, Creator = PropList.CREATOR } ) );
	}
}

[Title( "#spawnmenu.tab.weapons" ), Order( 1000 ), Icon( "colorize" )]
public sealed class WeaponsPage : ItemsPage
{
	protected override string Glyph => "colorize";

	protected override List<SpawnItem> GetItems()
	{
		return SpawnList.WEAPONS.Read( ServerSession.Lua.Lua );
	}

	protected override string GetIcon( SpawnItem item )
	{
		return StandIn.ForWeapon( item.Class, item.Model ) is { } weapon ? $"thumb:{weapon.WorldModel.ResourcePath}" : null;
	}
}

[Title( "#spawnmenu.tab.entity" ), Order( 2000 ), Icon( "category" )]
public sealed class EntitiesPage : ItemsPage
{
	protected override string Glyph => "category";

	protected override List<SpawnItem> GetItems()
	{
		return SpawnList.ENTITIES.Read( ServerSession.Lua.Lua );
	}
}

[Title( "#spawnmenu.tab.npcs" ), Order( 2005 ), Icon( "person" )]
public sealed class NpcsPage : ItemsPage
{
	protected override string Glyph => "person";

	protected override List<SpawnItem> GetItems()
	{
		return SpawnList.NPCS.Read( ServerSession.Lua.Lua );
	}
}

[Title( "#spawnmenu.entity.vehicle" ), Order( 2010 ), Icon( "directions_car" )]
public sealed class VehiclesPage : ItemsPage
{
	protected override string Glyph => "directions_car";

	protected override List<SpawnItem> GetItems()
	{
		return SpawnList.VEHICLES.Read( ServerSession.Lua.Lua );
	}
}

[Title( "#spawnmenu.tab.dupes" ), Order( 2020 ), Icon( "content_copy" )]
public sealed class DupesPage : ItemsPage
{
	private readonly LuaView view = ServerSession.Lua;

	protected override string Glyph => "content_copy";

	public DupesPage()
	{
		view.OnDupesChanged += RebuildOptions;
	}

	public override void OnDeleted()
	{
		base.OnDeleted();
		view.OnDupesChanged -= RebuildOptions;
	}

	// returns the player's own duplications, which clicking on puts in the duplicator
	protected override List<SpawnItem> GetItems()
	{
		return CreationApi.GetDupes( view.Lua ).Select( path => new SpawnItem( System.IO.Path.GetFileNameWithoutExtension( path ), "dupe_arm", "" )
		{
			Class = path,
			IsLocal = true,
			Image = System.IO.Path.ChangeExtension( path, ".jpg" )
		} ).ToList();
	}

	protected override void Rebuild()
	{
		var items = GetItems();
		AddOption( "apps", "#spawnmenu.entity.all", () => MakeGrid( items, items ) );
	}
}
