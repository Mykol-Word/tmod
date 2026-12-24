using System;
using Vector = System.Numerics.Vector3;

// the world as it looks right now, for gmod's lua to ask about
public sealed class ShownWorld : IGameWorld
{
	private const uint SOLID = 0x1;
	private const uint MONSTER = 0x2000000;
	private const uint STATIC_PROP = SOLID;
	private const int NOT_SOLID_FLAG = 4;
	private const float NORMAL_PITCH = 100;
	private const int AUTO_CHANNEL = 0;

	private readonly PlayerControl player;
	private readonly SoundView sounds;
	private readonly EffectView effects;
	private readonly Dictionary<string, ShownModel> models = new( StringComparer.OrdinalIgnoreCase );

	private WorldView World => player.World;

	public ShownWorld( PlayerControl player, SoundView sounds, EffectView effects )
	{
		this.effects = effects;
		this.player = player;
		this.sounds = sounds;
	}

	public (Vector Position, Vector Angles, float FieldOfView) Eyes => (player.Eyes.Position, new Vector( player.Eyes.Angles.pitch, player.Eyes.Angles.yaw, player.Eyes.Angles.roll ), player.Eyes.FieldOfView);
	public bool IsPlayerShown => World.ShowsPlayer;

	public bool HidesViewModel
	{
		get => player.ViewWeapon.IsHidden;
		set => player.ViewWeapon.IsHidden = value;
	}

	public (Vector Position, Vector Angles) GetPlace( Entity entity )
	{
		if ( World.FindIndex( entity.Index ) is not { } view )
			return (entity.GetVector( "m_vecOrigin" ), entity.GetVector( "m_angRotation" ));

		var place = view.GetTransform( World.ShownTime );

		if ( view.IsLocal && player.Prediction.IsActive )
			place.Position = player.Prediction.Origin;

		return (place.Position, ToVector( place.Rotation ));
	}

	public Vector GetVelocity( Entity entity )
	{
		if ( World.FindIndex( entity.Index ) is not { } view )
			return Vector.Zero;

		return view.IsLocal && player.Prediction.IsActive ? player.Prediction.Velocity : view.Velocity;
	}

	public (Vector Position, Vector Angles)? GetBone( Entity entity, string bone )
	{
		return World.FindIndex( entity.Index )?.GetBone( bone ) is { } place ? (place.Position, ToVector( place.Rotation )) : null;
	}

	public (Vector Position, Vector Angles)? GetAttachment( Entity entity, string attachment )
	{
		return World.FindIndex( entity.Index )?.GetAttachment( attachment ) is { } place ? (place.Position, ToVector( place.Rotation )) : null;
	}

	public TraceHit Trace( in TraceQuery query )
	{
		var trace = new MoveTrace( query.End );
		var half = (query.Maxs - query.Mins) / 2;
		var middle = (query.Maxs + query.Mins) / 2;
		var (start, end) = (query.Start + middle, query.End + middle);
		var low = Vector.Min( start, end ) - half - Vector.One;
		var high = Vector.Max( start, end ) + half + Vector.One;

		if ( !query.IgnoresWorld )
			World.Map.Collision.Clip( ref trace, start, end, half, (int)query.Mask );

		if ( !query.IgnoresWorld && (query.Mask & STATIC_PROP) != 0 )
		{
			foreach ( var shape in World.Map.PropShapes )
			{
				if ( shape.Overlaps( low, high ) )
					shape.Clip( ref trace, start, end, half );
			}
		}

		Entity found = null;

		foreach ( var view in World.All )
		{
			var before = (trace.Fraction, trace.IsStuck);

			if ( !IsSolid( view, query.Mask ) || !view.IsNear( low, high ) )
				continue;

			var last = trace;
			view.Clip( ref trace, start, end, half, low, high );

			if ( (trace.Fraction, trace.IsStuck) == before )
				continue;

			// asking lua is slow, so only what is actually hit is asked about
			if ( query.Filter( view.Entity ) )
				found = view.Entity;
			else
				trace = last;
		}

		var is_hit = trace.Fraction < 1 || trace.IsStuck;
		var contents = !is_hit ? 0 : found is null || !IsAlive( found ) ? SOLID : MONSTER;
		return new TraceHit( trace.Fraction, trace.Normal, is_hit, trace.IsStuck, found, "", contents );
	}

	public uint GetContents( Vector point )
	{
		return (uint)World.Map.Collision.GetContents( point );
	}

	public IModelInfo FindModel( string path )
	{
		if ( models.TryGetValue( path, out var known ) )
			return known;

		if ( World.Content.Models.Find( path ) is { } real )
			return models[path] = new ShownModel( real );

		return StandInProps.GetSize( path ) is { } size ? models[path] = new ShownModel( size, IsPerson( path ) ) : null;
	}

	public IGameSound PlaySound( in SoundRequest request )
	{
		var is_somewhere = request.Position is not null || request.Source is not null;
		return sounds.Play( new SoundCue
		{
			Path = request.Path,
			Entity = request.Source?.Index ?? 0,
			Origin = request.Position ?? (request.Source is { } source ? World.Lua.GetPlace( source ).Position : Vector.Zero),
			Level = is_somewhere ? (int)request.Level : 0,
			Pitch = request.Pitch / NORMAL_PITCH,
			Volume = request.Volume,
			Channel = is_somewhere ? request.Channel : AUTO_CHANNEL
		} );
	}

	public void StopSound( string name, LuaEntity source )
	{
		sounds.Stop( name, source.Index );
	}

	public IGameSound OpenSound( string path, bool is_online, bool has_place )
	{
		return is_online ? new StreamedSound( path, has_place ) : sounds.Open( path, has_place );
	}

	public double GetSoundLength( string name )
	{
		return sounds.GetLength( name );
	}

	public void ShowEffect( in EffectRequest request )
	{
		effects.Show( request );
	}

	public void ShowDecal( in DecalRequest request )
	{
		effects.Show( request );
	}

	public void PlayGesture( Entity entity, PlayerGesture gesture )
	{
		World.FindIndex( entity.Index )?.Character?.Play( gesture );
	}

	// returns true if a model of gmod's own is a person, by where it is kept
	private static bool IsPerson( string path )
	{
		return path.StartsWith( "models/player/", StringComparison.OrdinalIgnoreCase ) || path.StartsWith( "models/humans/", StringComparison.OrdinalIgnoreCase );
	}

	private static bool IsSolid( EntityView view, uint mask )
	{
		var entity = view.Entity;

		if ( !entity.IsVisible || entity.GetInt( "m_nSolidType" ) == 0 || (entity.GetInt( "m_usSolidFlags" ) & NOT_SOLID_FLAG) != 0 )
			return false;

		return (mask & (IsAlive( entity ) ? MONSTER : SOLID)) != 0;
	}

	// returns true for players and npcs, which traces can leave out
	private static bool IsAlive( Entity entity )
	{
		return entity.Class.FindSlot( "m_lifeState" ) >= 0 || entity.Class.FindSlot( "m_bPerformAvoidance" ) >= 0;
	}

	// returns angles the way gmod orders them
	public static Vector ToVector( Rotation rotation )
	{
		var angles = rotation.Angles();
		return new Vector( angles.pitch, angles.yaw, angles.roll );
	}
}

// what lua can know of a model that is shown
public sealed class ShownModel : IModelInfo
{
	public Vector Mins { get; }
	public Vector Maxs { get; }
	public int SkinCount { get; } = 1;
	public IReadOnlyList<string> Bones { get; } = [];
	public IReadOnlyList<string> Attachments { get; } = [];
	public IReadOnlyDictionary<int, SequenceInfo> Sequences { get; } = new Dictionary<int, SequenceInfo>();
	public IReadOnlyList<(string Name, int Count)> BodyGroups { get; } = [];

	// describes a model the server gave
	public ShownModel( ContentModel model ) : this( model.Model.Bounds )
	{
		SkinCount = Math.Max( model.Model.MaterialGroupCount, 1 );
		Bones = model.Model.Bones.AllBones.Select( bone => bone.Name ).ToList();
		Attachments = model.Model.Attachments.All.Select( attachment => attachment.Name ).ToList();
		Sequences = model.Sequences;
		BodyGroups = model.BodyGroups;
	}

	// describes a model of which only the size is known
	public ShownModel( BBox size, bool is_person = false )
	{
		if ( is_person )
		{
			Bones = BorrowedMotion.NAMES;
			Attachments = CharacterView.ATTACHMENTS;
		}

		Mins = size.Mins;
		Maxs = size.Maxs;
	}
}
