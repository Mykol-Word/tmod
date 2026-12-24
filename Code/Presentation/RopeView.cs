using System;

// shows a rope hanging between two entities
public sealed class RopeView : Component
{
	private const int POINTS = 12;
	private const float SLACK_ADDED = 100f;

	private LineRenderer line;

	public Entity Entity { get; set; }
	public WorldView World { get; set; }

	protected override void OnAwake()
	{
		line = AddComponent<LineRenderer>();
		line.UseVectorPoints = true;
		line.VectorPoints = new List<Vector3>();
	}

	// redraws the rope for a point in server time
	public void Refresh( double time )
	{
		var start = World.Find( Entity.GetInt( "m_hStartPoint" ) );
		var end = World.Find( Entity.GetInt( "m_hEndPoint" ) );
		line.Enabled = Entity.IsVisible && start is not null && end is not null;

		if ( !line.Enabled )
			return;

		var from = start.GetTransform( time ).PointToWorld( Entity.GetVector( "m_vecStartOffset" ) );
		var to = end.GetTransform( time ).PointToWorld( Entity.GetVector( "m_vecEndOffset" ) );
		var length = Entity.GetInt( "m_RopeLength" ) + Entity.GetInt( "m_Slack" ) - SLACK_ADDED;
		var distance = from.Distance( to );

		// a shallow hanging rope sags by about this much
		var sag = MathF.Sqrt( MathF.Max( 0, length - distance ) * distance * 3f / 8f );

		line.VectorPoints.Clear();

		for ( var i = 0; i < POINTS; i++ )
		{
			var fraction = i / (POINTS - 1f);
			line.VectorPoints.Add( Vector3.Lerp( from, to, fraction ) + Vector3.Down * sag * 4 * fraction * (1 - fraction) );
		}

		line.Width = MathF.Max( 0.5f, Entity.GetFloat( "m_Width" ) );
		line.Color = Color.Gray;
	}
}
