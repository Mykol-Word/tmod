using System;

// shows a rope hanging between two entities
public sealed class RopeView : Component
{
	private const int POINTS = 12;
	private const float SLACK_ADDED = 100f;
	private const float PICTURE_LENGTH = 16f;

	private LineRenderer line;
	private int covered = -1;

	public Entity Entity { get; set; }
	public WorldView World { get; set; }

	protected override void OnAwake()
	{
		line = Lines.Create( this );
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

		var sag = SourceMath.GetSag( length, distance );

		line.VectorPoints.Clear();

		for ( var i = 0; i < POINTS; i++ )
		{
			var fraction = i / (POINTS - 1f);
			line.VectorPoints.Add( Vector3.Lerp( from, to, fraction ) + Vector3.Down * sag * 4 * fraction * (1 - fraction) );
		}

		line.Width = MathF.Max( 0.5f, Entity.GetFloat( "m_Width" ) );
		line.Color = ScreenEffects.Unpack( (uint)Entity.GetInt( "m_clrRender" ) );
		Cover();
	}

	// puts the picture of the rope's material on it
	private void Cover()
	{
		var number = Entity.GetInt( "m_iRopeMaterialModelIndex" );

		if ( number == covered || World.Lua is null )
			return;

		covered = number;
		var material = World.Lua.Materials.Find( World.Client.GetModelName( number ) );

		if ( World.Images.Find( material.Texture ) is { } picture )
			Lines.SetPicture( line, picture, PICTURE_LENGTH, material.IsAdditive );
	}
}
