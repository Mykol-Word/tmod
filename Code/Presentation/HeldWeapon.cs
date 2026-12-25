using System;

// a weapon in a person's hand: the server's model if it gave one, or a shipped one like it
public sealed class HeldWeapon
{
	private const string HAND = "ValveBiped.Bip01_R_Hand";
	private const string MUZZLE = "muzzle";

	private readonly GameObject body;
	private readonly ModelRenderer renderer;
	private readonly ContentModel model;
	private readonly BonePose pose;
	private readonly Vector3 grip;
	private (Color Colour, Material Material) surface = (Color.White, null);

	// the shipped weapon, or null if this is the server's model
	public BaseWeaponModel StandIn { get; }

	public HeldWeapon( GameObject parent, WeaponStandIn stand_in )
	{
		body = GameObject.Clone( stand_in.WorldPath, new CloneConfig { Parent = parent, StartEnabled = true } );
		StandIn = body.GetComponent<BaseWeaponModel>();
		renderer = StandIn.Renderer;
	}

	public HeldWeapon( GameObject parent, ContentModel model )
	{
		this.model = model;
		body = new GameObject( parent, true, "weapon" );
		renderer = model.Model.BoneCount > 0 ? body.AddComponent<SkinnedModelRenderer>() : body.AddComponent<ModelRenderer>();
		renderer.Model = model.Model;

		if ( renderer is SkinnedModelRenderer skinned )
		{
			skinned.UseAnimGraph = false;
			pose = new BonePose( skinned );
		}

		// weapons made for gmod have the bone of the hand they are held by
		grip = model.Model.Bones.GetBone( HAND )?.LocalTransform.Position ?? Vector3.Zero;
	}

	// puts it in a hand
	public void Refresh( Transform hand, bool is_shown, LuaImages images, LuaEntity entity )
	{
		body.Enabled = is_shown;
		body.WorldTransform = StandIn.IsValid() ? hand : hand.WithPosition( hand.Position - hand.Rotation * grip );
		SetSurface( ScreenEffects.Unpack( EntityApi.GetColour( entity ) ), images.FindSurface( entity ) );
		model?.SetLook( renderer, images, entity );
		pose?.Update( images.Lua, entity );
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
