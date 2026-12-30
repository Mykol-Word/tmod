using Sandbox.Rendering;

// draws the crosshair of the weapon in hand
public sealed class Crosshair : Component
{
	private static readonly Color CAN_SHOOT = Color.White;
	private static readonly Color CANNOT_SHOOT = Color.Red;

	// what is drawn, which stays the same until something else has to be
	private readonly CommandList commands = new( "Crosshair" );
	private CameraComponent camera;
	private (Crosshairs.Draw Draw, Color Colour, Vector2 Size) drawn;

	protected override void OnPreRender()
	{
		if ( ServerSession.Player is not { IsAlive: true, IsSeated: false } player || !Hud.IsVisible( HudElement.Crosshair ) )
		{
			Attach( null );
			return;
		}

		var weapon = player.Weapon;
		var is_empty = weapon is not null && WeaponAmmo.UsesAmmo( weapon ) && WeaponAmmo.GetClip( weapon ) <= 0 && WeaponAmmo.GetReserve( player.Client.Player, weapon ) == 0;
		var draw = weapon is null ? null : StandIn.ForWeapon( player.Client.GetClassName( weapon ) )?.Crosshair;
		var wanted = (draw ?? Crosshairs.Pistol, is_empty ? CANNOT_SHOOT : CAN_SHOOT, Screen.Size);

		if ( wanted != drawn )
			Draw( wanted );

		Attach( Scene.Camera );
	}

	protected override void OnDisabled()
	{
		Attach( null );
	}

	private void Draw( (Crosshairs.Draw Draw, Color Colour, Vector2 Size) wanted )
	{
		drawn = wanted;
		commands.Reset();
		using var painter = Painter.Begin( commands, new Rect( Vector2.Zero, wanted.Size ) );
		wanted.Draw( painter, wanted.Size / 2, wanted.Colour );
	}

	// shows the crosshair on a camera instead of the last one, or nowhere
	private void Attach( CameraComponent target )
	{
		if ( camera == target )
			return;

		if ( camera.IsValid() )
			camera.RemoveCommandList( commands );

		camera = target;
		camera?.AddCommandList( commands, Stage.AfterPostProcess );
	}
}
