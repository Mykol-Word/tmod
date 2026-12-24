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

	private readonly WorldView world;
	private readonly SkinnedModelRenderer renderer;
	private readonly ModelRenderer weapon;
	private string held = "";

	// the entity index decides what the character wears
	public CharacterView( GameObject body, WorldView world, int index )
	{
		this.world = world;
		renderer = body.AddComponent<SkinnedModelRenderer>();
		renderer.Model = Model.Load( MODEL );
		renderer.Animation.Graph = Graph.Load( GRAPH );
		Dresser.GetOrCreate( renderer ).Apply( Outfits.Create( index ) );
		weapon = new GameObject( body, true, "weapon" ).AddComponent<ModelRenderer>();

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
		ShowWeapon( world.Client.Entities.FindHandle( entity.GetInt( "m_hActiveWeapon" ) ) );
	}

	// puts a weapon in the character's hand, or empties it
	private void ShowWeapon( Entity entity )
	{
		var name = entity is null ? "" : world.Client.GetClassName( entity );

		if ( name != held )
		{
			var stand_in = StandIn.ForWeapon( name );
			held = name;
			weapon.Model = stand_in?.WorldModel;
			renderer.Animation.Parameters.TrySet( "holdtype", stand_in?.HoldType ?? "none" );
		}

		weapon.Enabled = weapon.Model is not null;

		if ( renderer.TryGetBoneTransform( HAND, out var hand ) )
			weapon.WorldTransform = hand;
	}
}
