using System;

// puts things in people's hands that no shipped weapon resembles
public static class HeldItem
{
	private const string GRIP = "weapon_root_children";
	private const float LARGEST_IN_VIEW = 6f;

	// the middle of the palm from the grip, with the top of the thing leaning back to whoever holds it
	private static readonly Transform PALM = new( new Vector3( 0f, 0f, 1f ), Rotation.FromPitch( -50f ) );

	// view models that are only the person's own arms
	private static readonly string[] EMPTY_HANDS = ["arms", "hands"];

	// the shipped hands that hold it in first person
	public static WeaponStandIn Hands { get; } = StandIn.ForWeapon( "grenade" );

	// returns true if a weapon is a thing to show in the hand, from its models
	public static bool IsItem( string view_model, string world_model )
	{
		return !EMPTY_HANDS.Any( word => view_model.Contains( word, StringComparison.OrdinalIgnoreCase ) ) && StandInProps.GetSize( world_model ) is not null;
	}

	// shows a thing by its world model in the middle of an object, returning null if it is better left out
	public static ModelRenderer Show( GameObject hand, string world_model, float largest = float.PositiveInfinity )
	{
		var size = StandInProps.GetSize( world_model ).Value;
		var holder = new GameObject( hand, true, "item" );
		var scale = MathF.Min( 1f, largest / MathF.Max( size.Size.x, MathF.Max( size.Size.y, size.Size.z ) ) );
		holder.LocalTransform = new Transform( -size.Center * scale, Rotation.Identity, scale );
		return StandInProps.Show( holder, world_model, size );
	}

	// puts a thing where the shipped hands hold a grenade
	public static void Replace( ViewModel hands, string world_model )
	{
		var grenade = hands.Renderer;
		grenade.CreateBoneObjects = true;

		var grip = new GameObject( grenade.GetBoneObject( GRIP ), true, "grip" );
		grip.LocalTransform = PALM;

		if ( Show( grip, world_model, LARGEST_IN_VIEW ) is { } item )
		{
			item.RenderType = ModelRenderer.ShadowRenderType.Off;
			item.RenderOptions.Game = grenade.RenderOptions.Game;
			item.RenderOptions.Overlay = grenade.RenderOptions.Overlay;
		}

		grenade.RenderOptions.Game = false;
		grenade.RenderOptions.Overlay = false;
	}
}
