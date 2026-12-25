using System;

// one part of a creature: what it turns around, where it ends and the number of the part it hangs from, or -1
public sealed record CreaturePart( Vector3 Joint, Vector3 Tip, int Parent )
{
	// returns a part made from the box it fills
	public static CreaturePart Create( Transform place, Vector3 size, Vector3 joint, int parent )
	{
		var longest = size.x >= size.y && size.x >= size.z ? Vector3.Forward : size.y >= size.z ? Vector3.Left : Vector3.Up;
		var reach = place.Rotation * (longest * MathF.Max( size.x, MathF.Max( size.y, size.z ) ) / 2);
		var (one, other) = (place.Position + reach, place.Position - reach);
		return new CreaturePart( joint, one.Distance( joint ) > other.Distance( joint ) ? one : other, parent );
	}
}

// what a shipped creature looks like, the parts its bones move, and how it gets around
public sealed record CreatureBody( Model Model, IReadOnlyList<CreaturePart> Parts, string Gait )
{
	public const string WALKS = "walk";
	public const string FLIES = "fly";

	// how much of the creature's height a part can end above its lowest point to be a foot
	private const float FOOT_HEIGHT = 0.2f;

	// each leg as the numbers of its parts, from the hip to the foot
	public IReadOnlyList<int[]> Legs { get; } = Gait == WALKS ? FindLegs( Parts ) : [];

	// a leg is all that leads to one foot and no other
	private static List<int[]> FindLegs( IReadOnlyList<CreaturePart> parts )
	{
		var ends = parts.SelectMany( part => new[] { part.Joint.z, part.Tip.z } ).ToList();
		var highest_foot = MathX.Lerp( ends.Min(), ends.Max(), FOOT_HEIGHT );
		var feet = Enumerable.Range( 0, parts.Count ).Where( i => parts[i].Tip.z < highest_foot && parts.All( part => part.Parent != i ) ).ToList();
		var ways = feet.Select( foot => GetWay( parts, foot ) ).ToList();
		return ways.Select( way => way.Where( part => ways.Count( other => other.Contains( part ) ) == 1 ).Reverse().ToArray() ).ToList();
	}

	// returns a part and everything it hangs from
	private static List<int> GetWay( IReadOnlyList<CreaturePart> parts, int part )
	{
		var way = new List<int>();

		for ( ; part >= 0; part = parts[part].Parent )
		{
			way.Add( part );
		}

		return way;
	}
}
