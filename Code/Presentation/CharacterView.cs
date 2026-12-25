using System;
using Sandbox.Animation;

// shows a player or human npc as one of s&box's people
public sealed class CharacterView
{
	private const string HAND = "hold_R";
	// how weapons are held that point where the person looks
	private static readonly string[] AIMED = ["pistol", "rifle", "shotgun", "rpg", "physgun"];

	private const float NAME_HEIGHT = 82f;
	private const int FLAG_ON_GROUND = 1;
	private const int FLAG_DUCKING = 2;

	private readonly WorldView world;
	private readonly SkinnedModelRenderer renderer;
	private readonly GameObject body;
	private Physgun beam;
	private readonly BorrowedMotion motion;
	private readonly CharacterGesture gesturing;

	private readonly StandInPerson person;
	private (string Name, ContentModel Model) held = ("", null);
	private HeldWeapon weapon;
	private string hold_type = "none";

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
		gesturing = new CharacterGesture( renderer );

		if ( real is not null )
			motion = BorrowedMotion.Create( renderer, real );
		else
			person = new StandInPerson( renderer, model, index );

		if ( index != world.Client.PlayerIndex && world.Client.GetPlayer( index ) is { } player )
			AddName( body, player );
	}

	// shows who a player is above their head
	private static void AddName( GameObject body, PlayerInfo player )
	{
		var name = new GameObject( body, true, "name" );
		name.LocalPosition = Vector3.Up * NAME_HEIGHT;

		var panel = name.AddComponent<WorldPanel>();
		panel.PanelSize = new Vector2( 1024, 512 );
		panel.Billboard = TextRenderer.BillboardMode.Always;
		name.AddComponent<Nameplate>().Player = player;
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

	// poses the character the way its entity is moving
	public void Refresh( EntityView view )
	{
		var entity = view.Entity;
		var flags = entity.GetInt( "m_fFlags" );
		var is_player = entity.Class.FindSlot( "m_fFlags" ) >= 0;
		var velocity = view.WorldRotation.Inverse * view.Velocity;

		foreach ( var prefix in new[] { "move", "wish" } )
		{
			Set( $"{prefix}_x", velocity.x );
			Set( $"{prefix}_y", -velocity.y );
			Set( $"{prefix}_z", velocity.z );
		}

		Set( "wish_groundspeed", velocity.WithZ( 0 ).Length );
		Set( "b_grounded", !is_player || (flags & FLAG_ON_GROUND) != 0 );
		Set( "sit", view.Seat is null ? "not_sitting" : "sitting_01" );
		Set( "duck", (flags & FLAG_DUCKING) != 0 ? 1f : 0f );
		Set( "aim_body_pitch", entity.GetFloat( "m_angEyeAngles[0]" ) );
		Set( "aim_head_pitch", entity.GetFloat( "m_angEyeAngles[0]" ) );

		gesturing.Update( person?.Pose.Renderers ?? [renderer], entity.GetFloat( "m_angEyeAngles[0]" ), (flags & FLAG_DUCKING) != 0 ? 1 : 0 );

		var lua = world.Lua.Entities.Find( entity );
		motion?.Update( world.Lua, lua );
		person?.Pose.Update( world.Lua, lua );

		if ( entity.Class.FindSlot( "m_PlayerColor" ) >= 0 )
			person?.SetColour( entity.GetVector( "m_PlayerColor" ) );

		var weapon = world.Client.Entities.FindHandle( entity.GetInt( "m_hActiveWeapon" ) );
		ShowWeapon( weapon );

		if ( beam.IsValid() )
			ShowBeam( entity, weapon, Rotation.From( entity.GetFloat( "m_angEyeAngles[0]" ), entity.GetFloat( "m_angEyeAngles[1]" ), 0 ) );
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

	// tells everything that moves like the character what it does
	private void Tell( Action<GraphParameters> tell )
	{
		foreach ( var mover in person?.Pose.Renderers ?? [renderer] )
		{
			tell( mover.Animation.Parameters );
		}
	}

	private void Set( string name, float value )
	{
		Tell( parameters => parameters.TrySet( name, value ) );
	}

	private void Set( string name, bool value )
	{
		Tell( parameters => parameters.TrySet( name, value ) );
	}

	private void Set( string name, string value )
	{
		Tell( parameters => parameters.TrySet( name, value ) );
	}

	private void Trigger( string name )
	{
		Tell( parameters => parameters.TryTrigger( name ) );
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
			weapon = real is not null ? new HeldWeapon( body, real ) : stand_in is not null ? new HeldWeapon( body, stand_in ) : null;
			beam = name == PlayerControl.PHYSGUN ? Weapon.AddComponent<Physgun>() : null;
			hold_type = FindHoldType( entity, stand_in );
		}

		Set( "holdtype", hold_type );

		if ( weapon is not null && renderer.TryGetBoneTransform( HAND, out var hand ) )
			weapon.Refresh( motion?.MoveToHand( hand ) ?? hand, GetBone( HeldWeapon.HAND ), AIMED.Contains( hold_type ), world.FindIndex( entity.Index )?.IsReplacedByLua != true, world.Images, world.Lua.Entities.Find( entity ) );
	}

	// returns how a person holds a weapon, from what gmod calls that
	private string FindHoldType( Entity entity, WeaponStandIn stand_in )
	{
		if ( entity is null )
			return "none";

		return entity.Get( "m_strHoldType" ).Text?.ToLowerInvariant() switch
		{
			"pistol" or "revolver" or "duel" => "pistol",
			"smg" or "ar2" or "crossbow" => "rifle",
			"shotgun" => "shotgun",
			"rpg" => "rpg",
			"grenade" or "slam" => "holditem",
			"melee" or "melee2" or "knife" => "melee_weapons",
			"physgun" => "physgun",
			"normal" or "passive" or "fist" or "magic" or "camera" => "none",
			_ => stand_in?.HoldType ?? "none"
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
