using System;
using Sandbox;
using Sandbox.UI;

// a tab of the spawn menu that sorts what the server offers by category
public abstract class ItemsPage : BaseSpawnMenu
{
	protected abstract string Glyph { get; }

	// returns everything the tab offers
	protected abstract List<SpawnItem> GetItems( LuaFiles lua );

	// returns the picture shown for an item, or null to use the glyph
	protected virtual string GetIcon( SpawnItem item )
	{
		return null;
	}

	// lists a sidebar entry for everything and one for each category
	protected override void Rebuild()
	{
		var items = GetItems( ServerSession.Client.Lua );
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
		return new SpawnGrid { Items = items, Searched = searched, GetIcon = GetIcon, Glyph = Glyph };
	}
}

[Title( "#spawnmenu.tab.spawnlists" ), Order( 0 ), Icon( "view_list" )]
public sealed class PropsPage : ItemsPage
{
	private const string FIRST_LIST = "Construction Props";

	protected override string Glyph => "deployed_code";

	// returns every prop on every list once
	protected override List<SpawnItem> GetItems( LuaFiles lua )
	{
		return PropList.LoadAll().SelectMany( MakeItems ).DistinctBy( item => item.Command ).ToList();
	}

	protected override string GetIcon( SpawnItem item )
	{
		return StandInProps.FindModel( item.Command.Split( ' ' ).Last() ) is { } path ? $"thumb:{path}" : null;
	}

	// lists a sidebar entry for each list, with its groups as headings
	protected override void Rebuild()
	{
		var all = GetItems( null );

		foreach ( var list in PropList.LoadAll() )
		{
			var option = AddOption( "view_list", list.Title, () => MakeGrid( MakeItems( list ).ToList(), all ) );
			option.Tokenize = false;

			if ( list.Title == FIRST_LIST )
				SwitchOptionWhenReady( option );
		}
	}

	// returns the props on a list
	private static IEnumerable<SpawnItem> MakeItems( PropList list )
	{
		return list.Groups.SelectMany( group => group.Models.Select( model => new SpawnItem( System.IO.Path.GetFileNameWithoutExtension( model ), $"gm_spawn {model}", group.Title ) ) );
	}
}

[Title( "#spawnmenu.tab.weapons" ), Order( 1000 ), Icon( "colorize" )]
public sealed class WeaponsPage : ItemsPage
{
	protected override string Glyph => "colorize";

	protected override List<SpawnItem> GetItems( LuaFiles lua )
	{
		return SpawnList.GetWeapons( lua );
	}

	protected override string GetIcon( SpawnItem item )
	{
		return StandIn.ForWeapon( item.Command )?.IconPath;
	}
}

[Title( "#spawnmenu.tab.entity" ), Order( 2000 ), Icon( "category" )]
public sealed class EntitiesPage : ItemsPage
{
	protected override string Glyph => "category";

	protected override List<SpawnItem> GetItems( LuaFiles lua )
	{
		return SpawnList.GetEntities( lua );
	}
}

[Title( "#spawnmenu.tab.npcs" ), Order( 2005 ), Icon( "person" )]
public sealed class NpcsPage : ItemsPage
{
	protected override string Glyph => "person";

	protected override List<SpawnItem> GetItems( LuaFiles lua )
	{
		return SpawnList.GetNpcs();
	}
}

[Title( "#spawnmenu.entity.vehicle" ), Order( 2010 ), Icon( "directions_car" )]
public sealed class VehiclesPage : ItemsPage
{
	protected override string Glyph => "directions_car";

	protected override List<SpawnItem> GetItems( LuaFiles lua )
	{
		return SpawnList.GetVehicles();
	}
}
