using Sandbox.Utility;

// shows the beam between a player's physgun and what it holds, after the one in s&box's sandbox mode
public sealed class PhysgunBeam : Component
{
	private const string PHYSGUN = "weapon_physgun";
	private const float REACH = 4096f;
	private const float WIDTH = 1.5f;
	private const float MIDDLE = 0.33f;
	private const float FREQUENCY = 128f;
	private const float DAMPING = 0.8f;

	private static readonly Color COLOUR = new( 1.93f, 3.52f, 4f );

	private LineRenderer line;
	private Vector3.SpringDamped middle = new( 0, 0, FREQUENCY, DAMPING );

	public WorldView World { get; set; }
	public ViewWeapon View { get; set; }
	public PlayerControl Player { get; set; }

	protected override void OnStart()
	{
		line = Lines.Create( this );
		line.SplineInterpolation = 8;
		line.Color = COLOUR;
		line.Width = new Curve( new Curve.Frame( 0, 0.2f ), new Curve.Frame( 0.47f, 1 ), new Curve.Frame( 1, 0.1f ) ) { ValueRange = new( 0, WIDTH ) };
		line.CastShadows = false;
		line.Enabled = false;
	}

	// redraws the beam from where the weapon is now
	public void Refresh()
	{
		var was_shown = line.Enabled;
		line.Enabled = Player.IsAlive && !Player.IsSeated && Input.Down( "Attack1" ) && Player.Weapon is { } weapon && World.Client.GetClassName( weapon ) == PHYSGUN;

		if ( !line.Enabled )
			return;

		var camera = Scene.Camera.WorldTransform;
		var start = View.GetMuzzle().Position;
		var grabbed = Player.IsHoldingProp ? World.Find( Player.Weapon.GetInt( "m_hGrabbedEntity" ) ) : null;
		var end = grabbed?.WorldTransform.PointToWorld( Player.Weapon.GetVector( "m_vHitPosLocal" ) ) ?? GetAim( camera );
		var distance = start.Distance( end );
		var target = start + camera.Forward * distance * MIDDLE + Noise.FbmVector( 2, Time.Now * 400f, Time.Now * 100f );

		// the beam leaves along the barrel and swings towards the prop
		if ( !was_shown )
			middle = new Vector3.SpringDamped( target, target, FREQUENCY, DAMPING );

		middle.Target = target;
		middle.Update( Time.Delta );
		line.VectorPoints = new List<Vector3> { start, middle.Current, Vector3.Lerp( end, middle.Current, MIDDLE ), end };
	}

	// returns what the player is pointing at
	private Vector3 GetAim( Transform camera )
	{
		return Scene.Trace.Ray( camera.Position, camera.Position + camera.Forward * REACH ).Run().EndPosition;
	}
}
