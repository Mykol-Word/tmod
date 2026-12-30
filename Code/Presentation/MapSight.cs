using Vector = System.Numerics.Vector3;

// knows which parts of the map can be in sight, going by what was worked out when it was made
public sealed class MapSight : Component
{
	// the parts something looks from now, and those it did in the last frame
	private HashSet<int> looking = new();
	private HashSet<int> looked = new();
	private readonly List<bool[]> seen = new();
	private bool sees_all = true;

	public BspCollision Collision { get; set; }
	public BspVisibility Visibility { get; set; }

	// goes up whenever other parts come in sight
	public int Version { get; private set; }

	// has what can be seen from a place count as in sight, besides what the player sees
	public void Look( Vector place )
	{
		looking.Add( Collision.GetPart( place ) );
	}

	// returns true if any of these parts can be in sight, or if there are none to tell by
	public bool CanSee( IReadOnlyCollection<int> parts )
	{
		if ( sees_all || parts.Count == 0 )
			return true;

		foreach ( var part in parts )
		{
			foreach ( var from in seen )
			{
				if ( part >= 0 && part < from.Length && from[part] )
					return true;
			}
		}

		return false;
	}

	protected override void OnPreRender()
	{
		Look( Scene.Camera.WorldPosition );

		if ( !looking.SetEquals( looked ) )
		{
			seen.Clear();
			seen.AddRange( looking.Select( Visibility.GetSeen ) );
			sees_all = seen.Contains( null );
			Version++;
		}

		(looking, looked) = (looked, looking);
		looking.Clear();
	}
}
