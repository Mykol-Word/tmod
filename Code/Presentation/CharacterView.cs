using System;
using Sandbox.Animation;

// shows a player or human npc as one of s&box's people
public sealed class CharacterView
{
	private const string HAND = "hold_R";
	private const string FLOOR_SEAT = "sitting_ground_04";
	private const string LOWERED = "passive";
	private const string FLASH = "MuzzleFlash";
	private const float PAUSE_DISTANCE = 400f;
	private const int MAX_PAUSE = 6;
	// how weapons are held that point where the person looks
	private static readonly string[] AIMED = ["pistol", "rifle", "shotgun", "rpg", "physgun"];

	private const int FLAG_ON_GROUND = 1;
	private const int FLAG_DUCKING = 2;

	private readonly WorldView world;
	private readonly SkinnedModelRenderer renderer;
	private readonly SkinnedModelRenderer[] own_mover;
	private readonly GameObject body;
	private Physgun beam;

	// the weapon last seen and the server's count of its shots, which starts over after a few
	private (Entity Weapon, int Count) fired;
	private readonly BorrowedMotion motion;
	private readonly CharacterGesture gesturing;

	private readonly StandInPerson person;
	private (string Name, ContentModel Model) held = ("", null);
	private HeldWeapon weapon;
	private PlayerPose pose;
	private string hold_type = "none";

	// what gmod calls that, and how the weapon is held if it does not say
	private string gmod_hold_type;
	private string usual_hold_type = "none";

	// everything that moves like the character
	private SkinnedModelRenderer[] Movers => person?.Pose.Renderers ?? own_mover;

	// what shows the person themselves
	public SkinnedModelRenderer Renderer => renderer;

	// the shipped weapon in the character's hand, or null
	public BaseWeaponModel Weapon => weapon?.StandIn;

	// dresses like the model if it is not here, with the entity index deciding the rest
	public CharacterView( GameObject body, WorldView world, int index, string model, SkinnedModelRenderer real )
	{
		this.world = world;
		this.body = body;
		renderer = StandInPerson.AddBody( body );
		own_mover = [renderer];
		gesturing = new CharacterGesture( renderer );

		if ( real is not null )
			motion = BorrowedMotion.Create( renderer, real );
		else
			person = new StandInPerson( renderer, model, index );
	}

	// returns where one of gmod's bones is in the world, or null if a person has none like it
	public Transform? GetBone( string name )
	{
		return motion is not null ? motion.GetBone( name ) : person.GetBone( name );
	}

	// returns where one of the attachments gmod's players have is in the world, or null if a person has none like it
	public Transform? GetAttachment( string name )
	{
		return StandInPerson.FindAttachment( name, GetBone, body.WorldRotation );
	}

	// asks scripts how a player should stand
	public void UpdatePose( EntityView view )
	{
		var lua = world.Lua.Entities.Find( view.Entity );

		if ( lua.Kind == "Player" )
			pose = PoseApi.Update( world.Lua, lua, view.Velocity );
	}

	// poses the character the way its entity is moving
	public void Refresh( EntityView view )
	{
		var entity = view.Entity;
		var flags = entity.GetInt( "m_fFlags" );
		var is_player = entity.Class.FindSlot( "m_fFlags" ) >= 0;
		var velocity = view.WorldRotation.Inverse * view.Velocity;
		var lua = world.Lua.Entities.Find( entity );

		if ( (world.Lua.FrameNumber + entity.Index) % GetPause( view ) == 0 )
			UpdatePose( view );

		var is_ducked = pose?.IsDucked ?? (flags & FLAG_DUCKING) != 0;
		var moves = is_player ? (MoveType)entity.GetInt( "movetype" ) : MoveType.Walk;
		var is_sitting = pose?.IsSitting ?? view.Seat is not null;

		Set( "move_x", velocity.x );
		Set( "move_y", -velocity.y );
		Set( "move_z", velocity.z );
		Set( "wish_x", velocity.x );
		Set( "wish_y", -velocity.y );
		Set( "wish_z", velocity.z );
		Set( "wish_groundspeed", velocity.WithZ( 0 ).Length );
		Set( "b_grounded", !is_player || (flags & FLAG_ON_GROUND) != 0 && pose?.IsJumping != true );
		Set( "sit", !is_sitting ? "not_sitting" : pose?.IsOnFloor == true ? FLOOR_SEAT : "sitting_01" );
		Set( "duck", is_ducked ? 1f : 0f );
		Set( "b_swim", pose?.IsSwimming == true );
		Set( "b_noclip", !is_sitting && moves == MoveType.Noclip );
		Set( "b_climb", !is_sitting && moves == MoveType.Ladder );
		Set( "voice", world.Lua.Voices.GetValueOrDefault( entity.Index ) );
		Set( "aim_body_pitch", entity.GetFloat( "m_angEyeAngles[0]" ) );
		Set( "aim_head_pitch", entity.GetFloat( "m_angEyeAngles[0]" ) );

		gesturing.Update( Movers, entity.GetFloat( "m_angEyeAngles[0]" ), is_ducked ? 1 : 0 );
		motion?.Update( world.Lua, lua, pose?.Sequence );
		person?.Pose.Update( world.Lua, lua );

		if ( entity.Class.FindSlot( "m_PlayerColor" ) >= 0 )
			person?.SetColour( entity.GetVector( "m_PlayerColor" ) );

		var weapon = world.Client.Entities.FindHandle( entity.GetInt( "m_hActiveWeapon" ) );
		ShowWeapon( weapon );
		ShowFlash( weapon );

		if ( beam.IsValid() )
			ShowBeam( entity, weapon, Rotation.From( entity.GetFloat( "m_angEyeAngles[0]" ), entity.GetFloat( "m_angEyeAngles[1]" ), 0 ) );
	}

	// returns how many frames go by before scripts are asked for the pose again, which is more for people far away
	private static int GetPause( EntityView view )
	{
		var distance = view.WorldPosition.Distance( view.Scene.Camera.WorldPosition );
		return Math.Clamp( (int)(distance / PAUSE_DISTANCE) + 1, 1, MAX_PAUSE );
	}

	// plays something the server says the character does
	public void Play( PlayerGesture gesture )
	{
		switch ( gesture )
		{
			case PlayerGesture.AttackPrimary:
			case PlayerGesture.AttackSecondary:
				Trigger( "b_attack" );
				Weapon?.OnAttack();
				break;
			case PlayerGesture.Reload:
			case PlayerGesture.ReloadLoop:
				Trigger( "b_reload" );
				break;
			case PlayerGesture.Jump:
				Trigger( "b_jump" );
				break;
		}
	}

	// moves the character's hands, head and body, or ends that if there is no gesture
	public void Play( Gesture gesture )
	{
		if ( gesture is null )
			gesturing.Stop();
		else
			gesturing.Play( gesture );
	}

	private void Set( string name, float value )
	{
		foreach ( var mover in Movers )
		{
			mover.Animation.Parameters.TrySet( name, value );
		}
	}

	private void Set( string name, bool value )
	{
		foreach ( var mover in Movers )
		{
			mover.Animation.Parameters.TrySet( name, value );
		}
	}

	private void Set( string name, string value )
	{
		foreach ( var mover in Movers )
		{
			mover.Animation.Parameters.TrySet( name, value );
		}
	}

	private void Trigger( string name )
	{
		foreach ( var mover in Movers )
		{
			mover.Animation.Parameters.TryTrigger( name );
		}
	}

	// returns where the barrel of what the character holds ends, or null without a weapon
	public Transform? GetMuzzle()
	{
		return weapon?.GetMuzzle();
	}

	// returns where a bone of the weapon in the character's hand is in the world, or null
	public Transform? GetWeaponBone( string name )
	{
		return weapon?.GetBone( name );
	}

	// flashes the weapon's barrel when the server says it was fired
	private void ShowFlash( Entity entity )
	{
		var last = fired;
		fired = (entity, entity?.GetInt( "m_nMuzzleFlashParity" ) ?? 0);

		// shipped weapons flash as they are animated
		if ( entity is not null && entity == last.Weapon && fired.Count != last.Count && !Weapon.IsValid() )
			world.Lua.Effects.Play( FLASH, new EffectRequest( FLASH, body.WorldPosition ) { Entity = world.Lua.Entities.Find( entity ) } );
	}

	// puts a weapon in the character's hand, or empties it
	private void ShowWeapon( Entity entity )
	{
		var name = entity is null ? "" : world.Client.GetClassName( entity );
		var model = entity is null ? "" : world.Client.GetWorldModelName( entity );
		var real = model.Length > 0 && !world.Lua.StockWeapons.ContainsKey( name ) ? world.Content.Models.Find( model ) : null;

		if ( (name, real) != held )
		{
			var stand_in = StandIn.ForWeapon( name, model );
			held = (name, real);
			weapon?.Delete();
			weapon = real is not null ? new HeldWeapon( body, real ) : stand_in is not null ? new HeldWeapon( body, stand_in ) : HeldItem.IsItem( "", model ) ? new HeldWeapon( body, model ) : null;
			if ( name == EnergyLook.GUN && Weapon.IsValid() )
				EnergyLook.Apply( Weapon );

			beam = name == PlayerControl.PHYSGUN ? Weapon.AddComponent<Physgun>() : null;
			usual_hold_type = stand_in?.HoldType ?? "none";
			gmod_hold_type = null;
		}

		// weapons change this as they are lowered or aimed
		if ( (entity is null ? "" : WeaponApi.GetHoldType( world.Lua.Entities.Find( entity ) )) is var wanted && wanted != gmod_hold_type )
		{
			gmod_hold_type = wanted;
			hold_type = entity is null ? "none" : FindHoldType( wanted );
		}

		Set( "holdtype", hold_type );
		Set( "b_weapon_lower", gmod_hold_type == LOWERED );

		if ( weapon is not null && renderer.TryGetBoneTransform( HAND, out var hand ) )
			weapon.Refresh( motion?.MoveToHand( hand ) ?? hand, GetBone( HeldWeapon.HAND ), AIMED.Contains( hold_type ), world.FindIndex( entity.Index )?.IsReplacedByLua != true, world.Images, world.Lua.Entities.Find( entity ) );
	}

	// returns how a person holds a weapon, from what gmod calls that
	private string FindHoldType( string name )
	{
		return name.ToLowerInvariant() switch
		{
			"pistol" or "revolver" or "duel" => "pistol",
			"smg" or "ar2" or "crossbow" or LOWERED => "rifle",
			"shotgun" => "shotgun",
			"rpg" => "rpg",
			"grenade" or "slam" => "holditem",
			"melee" or "melee2" or "knife" => "melee_weapons",
			"physgun" => "physgun",
			"fist" => "melee_punch",
			"normal" or "magic" or "camera" => "none",
			_ => usual_hold_type
		};
	}

	// draws a physgun's beam while it holds something, as servers do not say when it only reaches
	private void ShowBeam( Entity entity, Entity weapon, Rotation aim )
	{
		var prop = world.Find( weapon.GetInt( "m_hGrabbedEntity" ) );

		if ( !PlayerActionApi.AllowsBeam( world.Lua, entity, weapon, prop is not null, prop?.Entity ) || prop is null )
		{
			beam.CloseBeam();
			return;
		}

		var end = prop.WorldTransform.PointToWorld( weapon.GetVector( "m_vHitPosLocal" ) );
		beam.UpdateBeam( new Transform( Weapon.GetMuzzleTransform().Position, aim ), aim.Forward, end, -aim.Forward, true, Physgun.FindColour( entity ) );
	}
}
