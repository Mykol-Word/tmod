// the bodies of npcs, which stay here after the server forgets them
public sealed class Corpses
{
	private const int MAX_CORPSES = 32;
	private const string CLASS = "class C_ClientRagdoll";
	private const string DIED = "CreateClientsideRagdoll";

	private static readonly string[] LOOKS = ["m_nSkin", "m_nBody"];

	private readonly WorldView world;
	private readonly List<Corpse> all = new();

	public Corpses( WorldView world )
	{
		this.world = world;
	}

	// returns the body lua knows as an entity, or null
	public Corpse Find( LuaEntity entity )
	{
		return all.Find( corpse => corpse.Lua == entity );
	}

	// leaves a body where something stands, returning null if it cannot have one
	public Corpse Add( EntityView dead )
	{
		var entity = dead.Entity;
		var source = world.Lua.Entities.Find( entity );

		if ( Corpse.Create( world, dead, dead.Velocity, entity.GetVector( "m_vecForce" ), entity.GetInt( "m_nForceBone" ) ) is not { } corpse )
			return null;

		if ( all.Count >= MAX_CORPSES )
			world.Lua.Entities.Remove( all[0].Lua );

		corpse.Lua = world.Lua.Entities.Create( CLASS, world.Lua.GetModel( source ) );
		CopyLook( corpse.Lua, source );
		corpse.Lua.Set( "m_hPlayer", source );
		all.Add( corpse );
		Tell( source, corpse );
		return corpse;
	}

	// gives a body the colours, skin and parts someone had
	private void CopyLook( LuaEntity body, LuaEntity dead )
	{
		body.Colour = EntityApi.GetColour( dead );
		body.Material = EntityApi.GetMaterial( world.Lua, dead );

		foreach ( var property in LOOKS )
		{
			body.Set( property, EntityApi.GetNumber( dead, property ) );
		}

		foreach ( var (group, choice) in dead.BodyGroups )
		{
			body.BodyGroups[group] = choice;
		}
	}

	// lets lua know something became a body
	public void Tell( LuaEntity dead, Corpse corpse )
	{
		world.Lua.RunHook( DIED, dead, corpse.Lua );
	}

	// takes away the bodies lua removed
	public void Update()
	{
		foreach ( var corpse in all.Where( corpse => !corpse.Lua.IsValid ).ToList() )
		{
			all.Remove( corpse );
			corpse.DestroyGameObject();
		}
	}
}
