using System;

// shows every entity the server sends, slightly in the past so that they move smoothly
public sealed class WorldView : Component
{

	// how far in the past gmod shows everything else, which servers count on when they judge shots
	private const uint MASK_SHOT = 0x4600400B;
	private const float DELAY = 0.1f;
	private const float MAX_DRIFT = 0.25f;
	private const float USUAL_GRAVITY = 600f;
	private const float CATCH_UP_SPEED = 3f;

	// how far things behind the player still throw shadows into what they see
	private const float NEAR = 400f;

	private readonly Dictionary<int, EntityView> entities = new();

	// the same by their numbers, as scripts ask for them all the time
	private readonly EntityView[] places = new EntityView[EntityList.MAX_ENTITIES];
	private readonly Dictionary<int, RopeView> ropes = new();

	// where everything solid is, found again once something may have moved
	private readonly BoxGrid<EntityView> solids = new();
	private bool are_solids_known;
	private double clock;
	private int last_tick = -1;
	private Frustum view;

	public GameClient Client { get; set; }
	public MapView Map { get; set; }
	public ServerContent Content { get; set; }

	// the scripts that change how entities look
	public ClientLua Lua { get; set; }
	public LuaImages Images { get; set; }

	// the bodies of what died
	public Corpses Corpses { get; private set; }
	public Debris Debris { get; private set; }

	// true while the player's own body is shown
	public bool ShowsPlayer { get; set; }

	// the server's time as far as it is known here
	public double Now => clock;

	// who the player watches the world through, or null
	public EntityView Watched { get; private set; }

	public IEnumerable<EntityView> All => entities.Values;

	// the point in server time the world is shown at
	public double ShownTime => clock - DELAY;

	protected override void OnStart()
	{
		Corpses = new Corpses( this );
		Debris = new Debris( this );
		Scene.Camera.RenderExcludeTags.Add( EntityView.UNSEEN );
		Client.Entities.OnRemoved += Remove;
	}

	protected override void OnDestroy()
	{
		Client.Entities.OnRemoved -= Remove;
		Map.Root.Destroy();

		// the engine remembers destroyed components for as long as no new ones of their kind are made
		(Map, Content, Lua, Images) = (null, null, null, null);
	}

	protected override void OnUpdate()
	{
		view = Scene.Camera.GetFrustum();
		UpdateClock();
		Corpses.Update();
		Debris.Update();
		Watched = SpectatorCamera.FindEyes( this );
		Scene.PhysicsWorld.Gravity = Vector3.Down * Client.GetSetting( "sv_gravity", USUAL_GRAVITY );

		foreach ( var view in entities.Values )
		{
			view.Refresh( ShownTime );
		}

		foreach ( var rope in ropes.Values )
		{
			rope.Refresh( ShownTime );
		}
	}

	// returns true if a ball is in front of the player or right beside them
	public bool IsWatched( Vector3 middle, float radius )
	{
		return middle.Distance( Scene.Camera.WorldPosition ) < NEAR + radius || view.IsInside( middle, radius, true );
	}

	// returns the view of the entity a handle points at, or null if there is none
	public EntityView Find( int handle )
	{
		return Client.Entities.FindHandle( handle ) is { } entity ? places[entity.Index] : null;
	}

	// returns the view of an entity by its number, or null if there is none
	public EntityView FindIndex( int index )
	{
		return index >= 0 && index < places.Length ? places[index] : null;
	}

	// returns what is solid and could touch a box in the world
	public List<EntityView> FindSolid( Vector3 low, Vector3 high )
	{
		UpdateSolids();
		return solids.Find( low, high );
	}

	// returns what is solid and could be touched by a box that moves in a straight line, given half its size
	public List<EntityView> FindSolidAlong( Vector3 start, Vector3 end, Vector3 half )
	{
		UpdateSolids();
		return solids.FindAlong( start, end, half );
	}

	// returns what a shot between two points hits, going past the one who fires it
	public ShotHit Shoot( Vector3 start, Vector3 end, Entity shooter = null )
	{
		var hit = Lua.World.Trace( new TraceQuery( start, end, default, default, MASK_SHOT, false, entity => entity != shooter ) );
		return new ShotHit( hit, Vector3.Lerp( start, end, hit.Fraction ), hit.Entity is null ? Map.Root : FindIndex( hit.Entity.Index ).GameObject );
	}

	// finds out where everything solid is, once for each time the server said something
	private void UpdateSolids()
	{
		if ( are_solids_known )
			return;

		are_solids_known = true;

		foreach ( var view in entities.Values )
		{
			view.TellReach( solids );
		}
	}

	// follows the server's time evenly, however unevenly snapshots arrive
	private void UpdateClock()
	{
		var newest = Client.Entities.Tick * (double)Client.TickInterval;
		var drift = newest - clock;
		clock += Math.Abs( drift ) > MAX_DRIFT ? drift : Time.Delta + (drift - Time.Delta) * Math.Min( 1, Time.Delta * CATCH_UP_SPEED );

		if ( Client.Entities.Tick == last_tick || Client.Entities.Tick < 0 )
			return;

		last_tick = Client.Entities.Tick;
		are_solids_known = false;

		foreach ( var entity in Client.Entities.All )
		{
			AddSnapshot( entity, newest );
		}
	}

	// passes an entity's latest state to its view, making one if it is new
	private void AddSnapshot( Entity entity, double time )
	{
		if ( places[entity.Index] is { } known )
		{
			known.AddSnapshot( time );
			return;
		}

		if ( entity.Class.FindSlot( "m_hStartPoint" ) >= 0 )
		{
			if ( !ropes.ContainsKey( entity.Index ) )
				ropes[entity.Index] = AddView<RopeView>( entity );

			ropes[entity.Index].Entity = entity;
			ropes[entity.Index].World = this;
			return;
		}

		var view = AddView<EntityView>( entity );
		entities[entity.Index] = places[entity.Index] = view;
		view.Entity = entity;
		view.World = this;
		view.AddSnapshot( time );
	}

	// returns a new component on an object of its own
	private T AddView<T>( Entity entity ) where T : Component, new()
	{
		return new GameObject( GameObject, true, $"{entity.Index} {Client.GetClassName( entity )}" ).AddComponent<T>();
	}

	// removes the view of an entity that is gone
	private void Remove( Entity entity )
	{
		if ( entities.Remove( entity.Index, out var view ) )
		{
			places[entity.Index] = null;
			solids.Remove( view );
			view.DestroyGameObject();
		}

		Client.NetworkVars.Remove( entity.GetHandle() );

		if ( ropes.Remove( entity.Index, out var rope ) )
			rope.DestroyGameObject();
	}
}
