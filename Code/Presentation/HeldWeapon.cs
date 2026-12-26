using System;

// a weapon in a person's hand: the server's model if it gave one, or a shipped one like it
public sealed class HeldWeapon
{
	public const string HAND = "ValveBiped.Bip01_R_Hand";
	private const string MUZZLE = "muzzle";

	// the middle of the palm, from the bone of the hand
	private static readonly Vector3 PALM = new( 3.5f, -1.5f, 0f );

	private readonly GameObject body;
	private readonly ModelRenderer renderer;
	private readonly ContentModel model;
	private readonly BonePose pose;
	private readonly Transform? grip;
	private (Color Colour, Material Material) surface = (Color.White, null);

	// the shipped weapon, or null if this is the server's model
	public BaseWeaponModel StandIn { get; }

	public HeldWeapon( GameObject parent, WeaponStandIn stand_in )
	{
		body = GameObject.Clone( stand_in.WorldPath, new CloneConfig { Parent = parent, StartEnabled = true } );
		StandIn = body.GetComponent<BaseWeaponModel>();
		renderer = StandIn.Renderer;
	}

	// a thing no shipped weapon resembles, by its world model
	public HeldWeapon( GameObject parent, string world_model )
	{
		body = new GameObject( parent, true, "weapon" );
		renderer = HeldItem.Show( body, world_model ) ?? body.AddComponent<ModelRenderer>( false );
	}

	public HeldWeapon( GameObject parent, ContentModel model )
	{
		this.model = model;
		body = new GameObject( parent, true, "weapon" );
		renderer = model.Model.BoneCount > 0 ? body.AddComponent<SkinnedModelRenderer>() : body.AddComponent<ModelRenderer>();
		renderer.Model = model.Model;

		if ( renderer is not SkinnedModelRenderer skinned )
			return;

		skinned.UseAnimGraph = false;
		pose = new BonePose( skinned );

		// held weapons show the start of their first animation, which can face another way than the model at rest
		if ( model.Sequences.Count > 0 )
		{
			skinned.Sequence.Name = model.Sequences.MinBy( pair => pair.Key ).Value.Name;
			skinned.Sequence.PlaybackRate = 0;
			skinned.SceneModel.Update( 0 );
			pose.Read();
		}

		// weapons made for gmod have the bone of the hand they are held by
		if ( model.Model.Bones.GetBone( HAND ) is { } bone )
			grip = pose.Places[bone.Index];
	}

	// puts it in a hand, given where shipped weapons are held and where gmod's bone of the hand is
	public void Refresh( Transform held, Transform? hand, bool is_aimed, bool is_shown, LuaImages images, LuaEntity entity )
	{
		body.Enabled = is_shown && !EntityApi.IsUndrawn( entity );
		body.WorldTransform = grip is { } bone && hand is { } wrist ? Fit( bone, wrist, is_aimed ? held.Rotation : null ) : held;

		// its model may just have been taken away with the hand it was in
		if ( !renderer.IsValid() )
			return;

		SetSurface( ScreenEffects.Unpack( EntityApi.GetColour( entity ) ), images.FindSurface( entity ) );
		model?.SetLook( renderer, images, entity );
		pose?.Update( images.Lua, entity );
	}

	// returns where a weapon goes for its bone of the hand to be at the hand's own, turned around the palm to aim another way if needed
	private static Transform Fit( Transform bone, Transform hand, Rotation? aim )
	{
		var rotation = hand.Rotation * bone.Rotation.Inverse;
		var place = new Transform( hand.Position - rotation * bone.Position, rotation );

		if ( aim is not { } wanted )
			return place;

		var palm = hand.Position + hand.Rotation * PALM;
		return new Transform( palm + wanted * (rotation.Inverse * (place.Position - palm)), wanted );
	}

	// gives it a colour and the material that covers it, if any
	private void SetSurface( Color colour, Material material )
	{
		if ( surface == (colour, material) )
			return;

		surface = (colour, material);
		renderer.Tint = colour;
		renderer.MaterialOverride = material;
	}

	// returns where its barrel ends
	public Transform GetMuzzle()
	{
		if ( StandIn.IsValid() )
			return StandIn.GetMuzzleTransform();

		return (renderer as SkinnedModelRenderer)?.GetAttachment( MUZZLE ) ?? new Transform( body.WorldTransform.PointToWorld( renderer.Model.Bounds.Center ), body.WorldRotation );
	}

	// returns where one of its bones is in the world, or null if it has none by that name
	public Transform? GetBone( string name )
	{
		return pose?.GetPlace( name );
	}

	public void Delete()
	{
		body.Destroy();
	}
}
