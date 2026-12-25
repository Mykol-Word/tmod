using System;
using System.Globalization;

// builds something like gmod's creatures and machines from how big their parts are
public static class StandInBodies
{
	private const string FILE = "stand_ins/bodies.txt";
	private const string BALL = "ball";

	// rounded parts are smaller than the boxes they are in, so they are made to stick out a little
	private const float SWELL = 1.15f;

	private static readonly Lazy<Dictionary<string, string[]>> lines = new( () => FileSystem.Mounted.ReadAllText( FILE )
		.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
		.Where( line => !line.StartsWith( '#' ) )
		.Select( line => line.Split( ' ' ) )
		.ToDictionary( words => words[0] ) );

	private static readonly Dictionary<string, CreatureBody> bodies = new();

	// returns what to show for a gmod model, or null if it is not a known creature or machine
	public static CreatureBody Find( string path )
	{
		path = path.ToLowerInvariant();

		if ( bodies.TryGetValue( path, out var known ) )
			return known;

		return bodies[path] = lines.Value.TryGetValue( path, out var words ) ? Build( words ) : null;
	}

	private static CreatureBody Build( string[] words )
	{
		var is_round = words[1] == BALL;
		var parts = new List<CreaturePart>();
		var corners = new List<Vector3>();
		var bones = new List<int>();

		foreach ( var part in words.Skip( 4 ) )
		{
			var numbers = part.Split( ',' ).Select( number => float.Parse( number, CultureInfo.InvariantCulture ) ).ToArray();
			var place = new Transform( new Vector3( numbers[0], numbers[1], numbers[2] ), Rotation.From( numbers[3], numbers[4], numbers[5] ) );
			var size = new Vector3( numbers[6], numbers[7], numbers[8] );
			var box = BBox.FromPositionAndSize( Vector3.Zero, size * (is_round ? SWELL : 1) );
			var shape = StandInShapes.GetCorners( is_round ? StandInShapes.BALL : StandInShapes.BOX, box ).Select( corner => place.PointToWorld( corner ) ).ToList();
			corners.AddRange( shape );
			bones.AddRange( shape.Select( _ => parts.Count ) );
			parts.Add( CreaturePart.Create( place, size, new Vector3( numbers[9], numbers[10], numbers[11] ), (int)numbers[12] ) );
		}

		var builder = Model.Builder.WithName( $"stand-in {words[0]}" );
		builder.AddMesh( StandInShapes.MakeMesh( StandInMaterials.Plain( Color.Parse( $"#{words[2]}" ).Value ), corners, bones ) );
		builder.AddCollisionMesh( corners, Enumerable.Range( 0, corners.Count ).ToList() );

		for ( var i = 0; i < parts.Count; i++ )
		{
			builder.AddBone( $"part{i}", parts[i].Joint, Rotation.Identity, parts[i].Parent < 0 ? null : $"part{parts[i].Parent}" );
		}

		return new CreatureBody( builder.Create(), parts, words[3] );
	}
}
