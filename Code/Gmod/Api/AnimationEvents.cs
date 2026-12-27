using System;
using Vector = System.Numerics.Vector3;

// does what the animations of one model say happens at points in them, like the sounds of a reload
public sealed class AnimationEvents
{
	private const string HOOK = "FireAnimationEvent";
	private const string MUZZLE_FLASH = "MuzzleFlash";
	private const string BLUE_GUN = "COMBINE";
	private const string SPARK = "Spark";
	private const string BRASS = "ShellEject";
	private const float BEFORE_START = -0.01f;

	// a smaller step back than this is not the start of another round
	private const float LOOP = 0.5f;

	// events with numbers of their own, of which there are several for things on attachments
	private const int LEFT_STEP = 6004;
	private const int LAST_STEP = 6009;
	private const int GROUND_STEPS = 6006;
	private const int LOUD_STEPS = 6008;
	private const float SOFT = 0.5f;
	private const string LEFT = "Left";
	private const string RIGHT = "Right";
	private const float GROUND_REACH = 48;
	private const string USUAL_FEET = "NPC_CombineS";
	private const int SPARKS = 5002;
	private const int SOUND = 5004;
	private const int EJECT = 6001;
	private const int FLASH = 5001;
	private const int NPC_FLASH = 5003;
	private const int BLUE_FLASH = 5;
	private const int DISPATCH = 9001;
	private const int ATTACHMENT_STEP = 10;
	private const int MAX_FLASHES = 4;
	private const int MAX_DISPATCHES = 10;
	private const int BRASS_ATTACHMENT = 2;

	// what the words of particle events are for scripts
	private static readonly Dictionary<string, int> PLACES = new( StringComparer.OrdinalIgnoreCase )
	{
		["start_at_origin"] = 0,
		["follow_origin"] = 1,
		["start_at_customorigin"] = 2,
		["start_at_attachment"] = 3,
		["follow_attachment"] = 4,
		["world_origin"] = 5
	};

	private int shown = -1;
	private float last;

	// does what happens between the last point in an animation and this one, where the script of what holds the model may stop it
	public void Follow( ClientLua lua, LuaEntity entity, LuaEntity scripted, int index, SequenceInfo sequence, float cycle, bool starts_over = false )
	{
		if ( starts_over || index != shown )
		{
			shown = index;
			last = BEFORE_START;
		}

		if ( sequence.Events.Count == 0 || cycle <= last && last - cycle < LOOP )
			return;

		var has_looped = cycle <= last;

		foreach ( var happening in sequence.Events )
		{
			if ( has_looped ? happening.Cycle > last || happening.Cycle <= cycle : happening.Cycle > last && happening.Cycle <= cycle )
				Fire( lua, entity, scripted, happening );
		}

		last = cycle;
	}

	private static void Fire( ClientLua lua, LuaEntity entity, LuaEntity scripted, MdlEvent happening )
	{
		var (position, angles) = lua.GetPlace( entity );

		if ( lua.Entities.CallScript( scripted, HOOK, VectorApi.Make( lua.Api, position ), AngleApi.Make( lua.Api, angles ), happening.Number, happening.Options, entity ).IsTrue )
			return;

		var words = happening.Options.Split( ' ', StringSplitOptions.RemoveEmptyEntries );

		switch ( happening.Name )
		{
			case "AE_CL_PLAYSOUND":
				lua.Sounds.Play( new SoundRequest( happening.Options ) { Source = scripted } );
				return;
			case "AE_CL_STOPSOUND":
				lua.World.StopSound( happening.Options, scripted );
				return;
			case "AE_CL_CREATE_PARTICLE_EFFECT":
				AddParticles( lua, entity, words );
				return;
			case "AE_CL_ENABLE_BODYGROUP":
				SetBodyGroup( lua, entity, happening.Options, 1 );
				return;
			case "AE_CL_DISABLE_BODYGROUP":
				SetBodyGroup( lua, entity, happening.Options, 0 );
				return;
			case "AE_CL_BODYGROUP_SET_VALUE":
				SetBodyGroup( lua, entity, words.FirstOrDefault(), int.TryParse( words.ElementAtOrDefault( 1 ), out var value ) ? value : 0 );
				return;
			case "AE_CLIENT_EFFECT_ATTACH" when words.Length > 0:
				Show( lua, entity, scripted, words[0], int.TryParse( words.ElementAtOrDefault( 1 ), out var attached ) ? attached : 0 );
				return;
			case "AE_MUZZLEFLASH" or "AE_NPC_MUZZLEFLASH":
				Show( lua, entity, scripted, MUZZLE_FLASH, 1, BLUE_GUN.Equals( words.FirstOrDefault(), StringComparison.OrdinalIgnoreCase ) ? BLUE_FLASH : 0 );
				return;
		}

		var attachment = (happening.Number % 100 / ATTACHMENT_STEP) + 1;
		var kind = happening.Number - (attachment - 1) * ATTACHMENT_STEP;

		if ( happening.Number is >= LEFT_STEP and <= LAST_STEP )
			Step( lua, entity, happening );
		else if ( happening.Number == SOUND )
			lua.Sounds.Play( new SoundRequest( happening.Options ) { Source = scripted } );
		else if ( kind is FLASH or NPC_FLASH && attachment <= MAX_FLASHES )
			Show( lua, entity, scripted, MUZZLE_FLASH, attachment );
		else if ( kind == DISPATCH && attachment <= MAX_DISPATCHES && words.Length > 0 )
			Show( lua, entity, scripted, words[0], attachment );
		else if ( happening.Number == SPARKS )
			Show( lua, entity, scripted, SPARK, 1 );
		else if ( happening.Number == EJECT )
			Show( lua, entity, scripted, BRASS, BRASS_ATTACHMENT );
		else
			lua.Api.ReportMissing( $"animation event {(happening.Name.Length > 0 ? happening.Name : $"{happening.Number}")}" );
	}

	// makes the sound of a foot, which is that of the ground under it for some
	private static void Step( ClientLua lua, LuaEntity entity, MdlEvent happening )
	{
		var side = (happening.Number - LEFT_STEP) % 2 == 0 ? LEFT : RIGHT;

		if ( happening.Number < GROUND_STEPS )
		{
			lua.Sounds.Play( new SoundRequest( $"{(happening.Options.Length > 0 ? happening.Options : USUAL_FEET)}.Footstep{side}" ) { Source = entity } );
			return;
		}

		var place = lua.GetPlace( entity ).Position;
		var ground = lua.World.Trace( new TraceQuery( place + Vector.UnitZ, place - Vector.UnitZ * GROUND_REACH, default, default, uint.MaxValue, false, null ) );

		if ( ground.IsHit && lua.Surfaces.Find( ground.Surface ) is { } surface )
			lua.Sounds.Play( new SoundRequest( surface.GetStep( side == RIGHT ) ) { Source = entity }, happening.Number < LOUD_STEPS ? SOFT : 1 );
	}

	private static void Show( ClientLua lua, LuaEntity entity, LuaEntity scripted, string effect, int attachment, int flags = 0 )
	{
		var (position, angles) = lua.GetAttachmentPlace( entity, attachment );
		lua.Effects.Play( effect, new EffectRequest( effect, position ) { Start = position, Angles = angles, Normal = SourceMath.GetAxes( angles ).Forward, Entity = scripted, Attachment = attachment, Flags = flags } );
	}

	// starts particles from the words of an event: their name, where they are, and which attachment by number or name
	private static void AddParticles( ClientLua lua, LuaEntity entity, string[] words )
	{
		if ( words.Length < 2 || !PLACES.TryGetValue( words[1], out var place ) )
			return;

		var name = words.ElementAtOrDefault( 2 ) ?? "";
		var attachment = int.TryParse( name, out var number ) ? number : (lua.FindModel( entity )?.Attachments.ToList().FindIndex( known => known.Equals( name, StringComparison.OrdinalIgnoreCase ) ) ?? -1) + 1;
		lua.CallGlobal( "ParticleEffectAttach", words[0], place, entity, attachment );
	}

	private static void SetBodyGroup( ClientLua lua, LuaEntity entity, string name, int choice )
	{
		var index = lua.FindModel( entity )?.BodyGroups.ToList().FindIndex( group => group.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) ) ?? -1;

		if ( index >= 0 )
			entity.BodyGroups[index] = choice;
	}
}
