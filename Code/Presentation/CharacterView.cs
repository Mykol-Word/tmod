using System;
using Sandbox.Animation;

// shows a player or human npc as one of s&box's people
public sealed class CharacterView
{
	private const string MODEL = "models/citizen_human/human.vmdl";
	private const string GRAPH = "animations/sandbox_player.ag";
	private const string HAND = "hold_R";
	private const float NAME_HEIGHT = 82f;
	private const int FLAG_ON_GROUND = 1;
	private const int FLAG_DUCKING = 2;
	private const string SHIRTS = "/shirt/";

	private readonly WorldView world;
	private readonly SkinnedModelRenderer renderer;
	private readonly GameObject body;
	private Physgun beam;
	private readonly BorrowedMotion motion;
	private readonly List<SkinnedModelRenderer> shirts = new();
	private string held = "";

	// the weapon in the character's hand, or null
	public BaseWeaponModel Weapon { get; private set; }

	// dresses like the model if it is not here, with the entity index deciding the rest
	public CharacterView( GameObject body, WorldView world, int index, string model, SkinnedModelRenderer real )
	{
		this.world = world;
		this.body = body;
		renderer = body.AddComponent<SkinnedModelRenderer>();
		renderer.Model = Model.Load( MODEL );
		renderer.Animation.Graph = Graph.Load( GRAPH );

		if ( real is not null )
		{
			motion = BorrowedMotion.Create( renderer, real );
		}
		else
		{
			Dresser.GetOrCreate( renderer ).Apply( Outfits.Create( model, index ) );
			shirts.AddRange( body.GetComponentsInChildren<SkinnedModelRenderer>().Where( part => part.Model.ResourcePath.Contains( SHIRTS ) ) );
		}

		if ( world.Client.GetPlayer( index ) is { } player )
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
		if ( motion is not null )
			return motion.GetBone( name );

		return BorrowedMotion.FindBone( name ) is { } bone && renderer.TryGetBoneTransform( bone, out var place ) ? place : null;
	}

	// returns where one of the attachments gmod's players have is in the world, or null if a person has none like it
	public Transform? GetAttachment( string name )
	{
		return name.ToLowerInvariant() switch
		{
			"eyes" or "mouth" or "forward" => FaceForward( GetBone( "ValveBiped.Bip01_Head1" ) ),
			"chest" => FaceForward( GetBone( "ValveBiped.Bip01_Spine2" ) ),
			"anim_attachment_rh" => GetBone( "ValveBiped.Bip01_R_Hand" ),
			"anim_attachment_lh" => GetBone( "ValveBiped.Bip01_L_Hand" ),
			_ => null
		};
	}

	// returns a place turned the way the whole person is, unlike bones
	private Transform? FaceForward( Transform? place )
	{
		return place is { } found ? found.WithRotation( body.WorldRotation ) : null;
	}

	// poses the character the way its entity is moving
	public void Refresh( EntityView view )
	{
		var entity = view.Entity;
		var flags = entity.GetInt( "m_fFlags" );
		var is_player = entity.Class.FindSlot( "m_fFlags" ) >= 0;
		var velocity = view.WorldRotation.Inverse * view.Velocity;
		var parameters = renderer.Animation.Parameters;

		foreach ( var prefix in new[] { "move", "wish" } )
		{
			parameters.TrySet( $"{prefix}_x", velocity.x );
			parameters.TrySet( $"{prefix}_y", -velocity.y );
			parameters.TrySet( $"{prefix}_z", velocity.z );
		}

		parameters.TrySet( "wish_groundspeed", velocity.WithZ( 0 ).Length );
		parameters.TrySet( "b_grounded", !is_player || (flags & FLAG_ON_GROUND) != 0 );
		parameters.TrySet( "duck", (flags & FLAG_DUCKING) != 0 ? 1f : 0f );
		parameters.TrySet( "aim_body_pitch", entity.GetFloat( "m_angEyeAngles[0]" ) );
		parameters.TrySet( "aim_head_pitch", entity.GetFloat( "m_angEyeAngles[0]" ) );

		motion?.Update();

		foreach ( var shirt in shirts )
		{
			shirt.Tint = GetColour( entity );
		}

		var weapon = world.Client.Entities.FindHandle( entity.GetInt( "m_hActiveWeapon" ) );
		ShowWeapon( weapon );

		if ( beam.IsValid() )
			ShowBeam( weapon, Rotation.From( entity.GetFloat( "m_angEyeAngles[0]" ), entity.GetFloat( "m_angEyeAngles[1]" ), 0 ) );
	}

	// plays something the server says the character does
	public void Play( PlayerGesture gesture )
	{
		var parameters = renderer.Animation.Parameters;

		switch ( gesture )
		{
			case PlayerGesture.AttackPrimary:
			case PlayerGesture.AttackSecondary:
				parameters.TryTrigger( "b_attack" );
				Weapon?.OnAttack();
				break;
			case PlayerGesture.Reload:
			case PlayerGesture.ReloadLoop:
				parameters.TryTrigger( "b_reload" );
				break;
			case PlayerGesture.Jump:
				parameters.TryTrigger( "b_jump" );
				break;
		}
	}

	// puts a weapon in the character's hand, or empties it
	private void ShowWeapon( Entity entity )
	{
		var name = entity is null ? "" : world.Client.GetClassName( entity );

		if ( name != held )
		{
			var stand_in = StandIn.ForWeapon( name );
			held = name;
			Weapon?.DestroyGameObject();
			Weapon = null;

			if ( stand_in is not null )
				Weapon = GameObject.Clone( stand_in.WorldPath, new CloneConfig { Parent = body, StartEnabled = true } ).GetComponent<BaseWeaponModel>();

			beam = name == PlayerControl.PHYSGUN ? Weapon.AddComponent<Physgun>() : null;
			renderer.Animation.Parameters.TrySet( "holdtype", stand_in?.HoldType ?? "none" );
		}

		if ( Weapon.IsValid() && renderer.TryGetBoneTransform( HAND, out var hand ) )
			Weapon.WorldTransform = motion?.MoveToHand( hand ) ?? hand;
	}

	// returns the colour a player chose, brightened as it only tints clothes that are not white here
	private static Color GetColour( Entity entity )
	{
		if ( entity.Class.FindSlot( "m_PlayerColor" ) < 0 )
			return Color.White;

		var colour = entity.GetVector( "m_PlayerColor" );
		var most = MathF.Max( colour.X, MathF.Max( colour.Y, colour.Z ) );
		return most <= 0 ? Color.White : new Color( colour.X / most, colour.Y / most, colour.Z / most );
	}

	// draws a physgun's beam while it holds something, as servers do not say when it only reaches
	private void ShowBeam( Entity weapon, Rotation aim )
	{
		if ( world.Find( weapon.GetInt( "m_hGrabbedEntity" ) ) is not { } prop )
		{
			beam.CloseBeam();
			return;
		}

		var end = prop.WorldTransform.PointToWorld( weapon.GetVector( "m_vHitPosLocal" ) );
		beam.UpdateBeam( new Transform( Weapon.GetMuzzleTransform().Position, aim ), aim.Forward, end, -aim.Forward, prop.GameObject );
	}
}
