using Sandbox.Citizen;

// the citizen only ships with the older kind of animation graph that this helper drives
#pragma warning disable CS0618

// shows a player or human npc as a citizen
public sealed class CharacterView
{
	private const string MODEL = "models/citizen/citizen.vmdl";
	private const string HAND = "hold_R";
	private const int FLAG_ON_GROUND = 1;
	private const int FLAG_DUCKING = 2;

	private readonly WorldView world;
	private readonly SkinnedModelRenderer renderer;
	private readonly CitizenAnimationHelper animation;
	private readonly ModelRenderer weapon;
	private string held = "";

	public CharacterView( GameObject body, WorldView world )
	{
		this.world = world;
		renderer = body.AddComponent<SkinnedModelRenderer>();
		renderer.Model = Model.Load( MODEL );
		animation = body.AddComponent<CitizenAnimationHelper>();
		animation.Target = renderer;
		weapon = new GameObject( body, true, "weapon" ).AddComponent<ModelRenderer>();
	}

	// poses the character the way its entity is moving
	public void Refresh( EntityView view )
	{
		var entity = view.Entity;
		var flags = entity.GetInt( "m_fFlags" );
		var is_player = entity.Class.FindSlot( "m_fFlags" ) >= 0;
		var look = Rotation.From( entity.GetFloat( "m_angEyeAngles[0]" ), view.WorldRotation.Yaw(), 0 );

		animation.WithVelocity( view.Velocity );
		animation.WithWishVelocity( view.Velocity );
		animation.WithLook( look.Forward );
		animation.IsGrounded = !is_player || (flags & FLAG_ON_GROUND) != 0;
		animation.DuckLevel = (flags & FLAG_DUCKING) != 0 ? 1 : 0;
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
			animation.HoldType = stand_in?.HoldType ?? CitizenAnimationHelper.HoldTypes.None;
		}

		weapon.Enabled = weapon.Model is not null;

		if ( renderer.TryGetBoneTransform( HAND, out var hand ) )
			weapon.WorldTransform = hand;
	}
}
