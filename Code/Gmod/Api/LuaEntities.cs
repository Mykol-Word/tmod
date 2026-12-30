using System;
using Vector = System.Numerics.Vector3;

// every entity as lua holds it, and the scripts that belong to them
public sealed class LuaEntities
{
	private const string WEAPON_PROPERTY = "m_iPrimaryAmmoType";
	private const string PLAYER_PROPERTY = "m_angEyeAngles[0]";
	private const string NPC_PROPERTY = "m_bPerformAvoidance";
	private const string SCORE_PROPERTY = "m_iPing.000";
	private const string VEHICLE_PROPERTY = "m_vecEyeExitEndpoint";

	private readonly ClientLua lua;
	private readonly Dictionary<Entity, LuaEntity> known = new();
	private readonly List<LuaEntity> client_only = new();
	private readonly Queue<LuaEntity> created = new();
	private readonly List<LuaEntity> players = new();
	private readonly List<LuaEntity> weapons = new();
	private readonly List<LuaEntity> changed = new();
	private readonly List<LuaEntity> thinkers = new();

	// the server's entities that lua was given last, in a list that is another once one appears or goes
	private IReadOnlyList<Entity> given;

	// every entity, in a list that is another once one appears or goes, and the server's entities it was made from
	private IReadOnlyList<LuaEntity> listed;
	private IReadOnlyList<Entity> listed_from;
	private Entity scores;

	// the last snapshot and command the server's entities were looked through after
	private (int Snapshot, int Command) seen;

	// what holds the scoreboard's numbers, or null while the server sent none
	public Entity Scores => scores ??= lua.Client.Entities.All.FirstOrDefault( entity => entity.Class.FindSlot( SCORE_PROPERTY ) >= 0 );

	// what gmod gives where there is no entity
	public LuaEntity Null { get; }

	// every entity that exists, in the order of their numbers
	public IReadOnlyList<LuaEntity> All
	{
		get
		{
			if ( listed is null || listed_from != lua.Client.Entities.All )
			{
				listed_from = lua.Client.Entities.All;
				listed = listed_from.Select( Find ).Concat( client_only ).ToArray();
			}

			return listed;
		}
	}

	// every player who is known here
	public IReadOnlyList<LuaEntity> Players => players;

	// every weapon the server has told of
	public IReadOnlyList<LuaEntity> Weapons => weapons;

	public LuaEntities( ClientLua lua )
	{
		this.lua = lua;
		Null = new LuaEntity { Meta = lua.Api.GetClass( "Entity" ) };
		lua.Client.Entities.OnRemoved += Remove;
	}

	// stops following the server's entities
	public void Stop()
	{
		lua.Client.Entities.OnRemoved -= Remove;
	}

	// returns the entity lua knows the server's by
	public LuaEntity Find( Entity entity )
	{
		if ( entity is null )
			return Null;

		if ( known.TryGetValue( entity, out var found ) )
			return found;

		found = new LuaEntity
		{
			Source = entity,
			Index = entity.Index,
			IsValid = true,
			ClassName = entity.Class.FindSlot( PLAYER_PROPERTY ) >= 0 ? "player" : GetClassName( entity ),
			Meta = lua.Api.GetClass( GetMetaName( entity ) )
		};
		known[entity] = found;
		created.Enqueue( found );

		if ( found.Kind == "Player" )
			players.Add( found );
		else if ( found.Kind == "Weapon" )
			weapons.Add( found );

		return found;
	}

	public LuaEntity FindIndex( int index )
	{
		return Find( lua.Client.Entities.Find( index ) );
	}

	public LuaEntity FindHandle( int handle )
	{
		return handle == Entity.NO_HANDLE ? Null : Find( lua.Client.Entities.FindHandle( handle ) );
	}

	// makes an entity only this client has
	public LuaEntity Create( string class_name, string model = null, string kind = "Entity" )
	{
		var entity = new LuaEntity { Index = LuaEntity.CLIENT_ONLY, ClassName = class_name, Model = model, IsValid = true, Position = Vector.Zero, Angles = Vector.Zero, Meta = lua.Api.GetClass( kind ) };
		client_only.Add( entity );
		listed = null;
		ForgetLists( entity );
		return entity;
	}

	// removes an entity only this client has
	public void Remove( LuaEntity entity )
	{
		if ( !client_only.Remove( entity ) )
			return;

		listed = null;
		End( entity );
	}

	// gives lua the entities that appeared since the last frame, and runs their scripts
	public void Update()
	{
		if ( given != lua.Client.Entities.All )
		{
			given = lua.Client.Entities.All;

			foreach ( var entity in given )
			{
				Find( entity );
			}
		}

		var is_changed = created.Count > 0;

		while ( created.TryDequeue( out var entity ) )
		{
			if ( !entity.IsValid )
				continue;

			Prepare( entity );
			ForgetLists( entity );
			lua.RunHook( "OnEntityCreated", entity );
			CallScript( entity, "Initialize" );
			lua.RunHook( "NetworkEntityCreated", entity );
		}

		var now = (lua.Client.Entities.Tick, lua.Client.ProcessedCommand);

		if ( is_changed || now != seen )
			Look();

		seen = now;

		// scripts that are told may add or remove others
		foreach ( var entity in changed )
		{
			entity.SeenVersion = entity.Source.Version;
			NetworkVarApi.TellChanges( lua, entity );
		}

		changed.Clear();

		foreach ( var entity in thinkers.Concat( client_only.Where( Thinks ) ).ToList() )
		{
			if ( !entity.IsValid || entity.NextThink > lua.Time )
				continue;

			// a later time to think at only counts if the script says so
			if ( !CallScript( entity, "Think" ).IsTrue )
				entity.NextThink = 0;
		}

		var gravity = new Vector( 0, 0, -lua.Client.GetSetting( "sv_gravity", 600 ) );

		foreach ( var entity in client_only.Where( entity => entity.Physics is not null ).ToList() )
		{
			entity.Physics.Update( (float)lua.FrameTime, gravity );
		}
	}

	// finds which of the server's entities changed since they were last looked at, and which have scripts that think
	private void Look()
	{
		thinkers.Clear();

		foreach ( var entity in known.Values )
		{
			entity.Settle( lua.Client.ProcessedCommand );

			if ( entity.SeenVersion != entity.Source.Version )
				changed.Add( entity );

			if ( Thinks( entity ) )
				thinkers.Add( entity );
		}
	}

	// returns true if an entity's script does something all the time, where weapons think with the player's commands and effects say by it whether they are done
	private static bool Thinks( LuaEntity entity )
	{
		return !entity.Table["Think"].IsNil && entity.Kind != "Weapon" && entity.ClassName != EffectApi.CLASS;
	}

	// gives an entity what lua registered for its class
	public void Prepare( LuaEntity entity )
	{
		var library = entity.Meta == lua.Api.GetClass( "Weapon" ) ? "weapons" : "scripted_ents";

		if ( lua.CallLibrary( library, "Get", entity.ClassName ).Table is not { } script )
			return;

		entity.Table = script;
		script["Entity"] = entity;

		if ( library == "weapons" )
			script["Weapon"] = entity;

		CallMethod( entity, "InstallDataTable" );
		CallScript( entity, "SetupDataTables" );
	}

	// calls what an entity's script has under a name, if anything
	public LuaValue CallScript( LuaEntity entity, string name, params ReadOnlySpan<LuaValue> arguments )
	{
		return entity.Table[name] is { IsNil: false } function ? lua.Call( function, [entity, .. arguments] ) : default;
	}

	private void CallMethod( LuaEntity entity, string name )
	{
		if ( lua.Api.Find( entity.Meta, name ) is { IsNil: false } method )
			lua.Call( method, entity );
	}

	private void Remove( Entity entity )
	{
		if ( entity == scores )
			scores = null;

		if ( known.Remove( entity, out var found ) )
			End( found );
	}

	private void End( LuaEntity entity )
	{
		players.Remove( entity );
		weapons.Remove( entity );
		lua.RunHook( "EntityRemoved", entity, LuaValue.False );
		CallScript( entity, "OnRemove", LuaValue.False );
		entity.IsValid = false;
		ForgetLists( entity );
	}

	// has gmod's scripts list entities anew, which they only do when they are told to
	private void ForgetLists( LuaEntity entity )
	{
		lua.CallGlobal( "InvalidateInternalEntityCache", entity.Kind == "Player" );
	}

	// returns the class lua knows an entity by, where those only the server has a name for go by what they are here
	private string GetClassName( Entity entity )
	{
		var name = lua.Client.GetClassName( entity );
		return name == entity.Class.Name ? $"class C_{name[1..]}" : name;
	}

	private static string GetMetaName( Entity entity )
	{
		var type = entity.Class;

		if ( type.FindSlot( PLAYER_PROPERTY ) >= 0 )
			return "Player";

		if ( type.FindSlot( WEAPON_PROPERTY ) >= 0 )
			return "Weapon";

		if ( type.FindSlot( NPC_PROPERTY ) >= 0 )
			return "NPC";

		return type.FindSlot( VEHICLE_PROPERTY ) >= 0 ? "Vehicle" : "Entity";
	}
}
