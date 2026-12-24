using System;

// one of the things gmod's context menu can do to an entity, until its own lua can run
public sealed record EntityAction( string Name, string Label, string Icon, Func<EntityView, bool> IsOffered )
{
	private const int EDICT_BITS = 13;
	private const int NO_COLLISION_GROUP = 20;
	private const float REACH = 1024f;
	private const string PROP = "prop_physics";
	private const string RAGDOLL = "prop_ragdoll";

	// a value to pick from, sent along with the action
	public sealed record Choice( string Group, string Label, bool IsPicked, byte[] Values );

	// in the order gmod lists them, where the server decides again whether each is allowed
	public static readonly EntityAction[] All =
	{
		new( "bodygroups", "Bodygroups", "link", view => GetBodies( view ).Any() ) { Choices = GetBodies },
		new( "skin", "Skin", "palette", view => GetSkins( view ).Any() ) { Choices = GetSkins },
		new( "ignite", "Ignite", "local_fire_department", view => Burns( view ) && !IsOnFire( view ) ),
		new( "extinguish", "Extinguish", "water_drop", IsOnFire ),
		new( "remove", "Remove", "delete", view => true ),
		new( "gravity", "Gravity", null, view => GetClass( view ) is PROP or RAGDOLL ) { IsOn = view => !GetFlag( view, "gravity_disabled" ) },
		new( "collision_off", "Disable collisions", "blur_on", view => !IsUncollided( view ) ),
		new( "collision_on", "Enable collisions", "blur_off", IsUncollided ),
		new( "statue", "Make statue", "lock", view => GetClass( view ) == RAGDOLL && !GetFlag( view, "IsStatue" ) ),
		new( "statue_stop", "Unmake statue", "lock_open", view => GetClass( view ) == RAGDOLL && GetFlag( view, "IsStatue" ) )
	};

	// tells whether a setting is on, or null for an action that is not a setting
	public Func<EntityView, bool> IsOn { get; private init; }

	// lists what can be picked, or null for an action done as it is
	public Func<EntityView, IEnumerable<Choice>> Choices { get; private init; }

	// returns true if an entity is near enough and of a kind that anything can be done to
	public static bool CanTarget( EntityView view, Vector3 eyes )
	{
		return !view.IsPlayer && view.WorldPosition.Distance( eyes ) <= view.Size + REACH;
	}

	// asks the server to do this to an entity
	public void Send( EntityView view, params byte[] values )
	{
		var writer = new BitWriter();
		writer.WriteString( Name );
		writer.WriteBits( (uint)view.Entity.Index, EDICT_BITS );
		writer.WriteBytes( values );

		if ( !view.World.Client.SendNetMessage( "properties", writer ) )
			Log.Info( "this server has no context menu" );
	}

	private static string GetClass( EntityView view )
	{
		return view.World.Client.GetClassName( view.Entity );
	}

	private static bool GetFlag( EntityView view, string name )
	{
		return view.World.Client.NetworkVars.Get<bool>( view.Entity.GetHandle(), name );
	}

	private static bool IsUncollided( EntityView view )
	{
		return view.Entity.GetInt( "m_CollisionGroup" ) == NO_COLLISION_GROUP;
	}

	private static bool Burns( EntityView view )
	{
		return GetClass( view ).StartsWith( PROP ) || GetClass( view ).StartsWith( RAGDOLL ) || GetClass( view ).StartsWith( "npc_" );
	}

	private static bool IsOnFire( EntityView view )
	{
		return view.World.Client.Entities.All.Any( entity => entity.Class.Name == "CEntityFlame" && Entity.GetIndex( entity.GetInt( "m_hEntAttached" ) ) == view.Entity.Index );
	}

	private static IEnumerable<Choice> GetSkins( EntityView view )
	{
		var count = view.Real?.Model.MaterialGroupCount ?? 0;
		return count < 2 ? [] : Enumerable.Range( 0, count ).Select( i => new Choice( null, $"Skin {i}", view.Entity.GetInt( "m_nSkin" ) == i, [(byte)i] ) );
	}

	// returns every version of every part of the model that has more than one
	private static IEnumerable<Choice> GetBodies( EntityView view )
	{
		var packed = view.Entity.GetInt( "m_nBody" );
		var id = 0;

		foreach ( var (name, count) in view.Real?.BodyGroups ?? [] )
		{
			for ( var i = 0; count > 1 && i < count; i++ )
			{
				yield return new Choice( name, $"Model {i + 1}", packed % count == i, [(byte)id, (byte)i] );
			}

			packed /= Math.Max( 1, count );
			id++;
		}
	}
}
