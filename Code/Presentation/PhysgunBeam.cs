// shows the beam between a player's physgun and what it holds
public sealed class PhysgunBeam : Component
{
	private const int POINTS = 16;
	private const float REACH = 4096f;
	private const float WIDTH = 1.5f;

	private static readonly Color COLOUR = new( 0.3f, 1.6f, 2f );

	private LineRenderer line;

	public WorldView World { get; set; }
	public ViewWeapon View { get; set; }
	public PlayerControl Player { get; set; }

	protected override void OnStart()
	{
		line = AddComponent<LineRenderer>();
		line.UseVectorPoints = true;
		line.VectorPoints = new List<Vector3>();
		line.Color = COLOUR;
		line.Width = WIDTH;
		line.Additive = true;
		line.Opaque = false;
		line.CastShadows = false;
	}

	// redraws the beam from where the weapon is now
	public void Refresh()
	{
		line.Enabled = Player.IsAlive && Player.Weapon is { } weapon && World.Client.GetClassName( weapon ) == "weapon_physgun" && Input.Down( "Attack1" );

		if ( !line.Enabled )
			return;

		var camera = Scene.Camera.WorldTransform;
		var start = View.GetMuzzle();
		var grabbed = World.Find( Player.Weapon.GetInt( "m_hGrabbedEntity" ) );
		var end = grabbed is null ? GetAim( camera ) : grabbed.WorldTransform.PointToWorld( Player.Weapon.GetVector( "m_vHitPosLocal" ) );

		// the beam leaves along the barrel and bends towards the prop
		var bend = start + camera.Forward * start.Distance( end ) / 2;
		line.VectorPoints.Clear();

		for ( var i = 0; i < POINTS; i++ )
		{
			var fraction = i / (POINTS - 1f);
			line.VectorPoints.Add( Vector3.Lerp( Vector3.Lerp( start, bend, fraction ), Vector3.Lerp( bend, end, fraction ), fraction ) );
		}
	}

	// returns what the player is pointing at
	private Vector3 GetAim( Transform camera )
	{
		return Scene.Trace.Ray( camera.Position, camera.Position + camera.Forward * REACH ).Run().EndPosition;
	}
}
