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

	private static readonly Dictionary<string, Model> models = new();

	// returns what to show for a gmod model, or null if it is not a known creature or machine
	public static Model Find( string path )
	{
		path = path.ToLowerInvariant();

		if ( models.TryGetValue( path, out var known ) )
			return known;

		return models[path] = lines.Value.TryGetValue( path, out var words ) ? Build( words ) : null;
	}

	private static Model Build( string[] words )
	{
		var is_round = words[1] == BALL;
		var corners = new List<Vector3>();

		foreach ( var part in words.Skip( 3 ) )
		{
			var numbers = part.Split( ',' ).Select( number => float.Parse( number, CultureInfo.InvariantCulture ) ).ToArray();
			var place = new Transform( new Vector3( numbers[0], numbers[1], numbers[2] ), Rotation.From( numbers[3], numbers[4], numbers[5] ) );
			var box = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( numbers[6], numbers[7], numbers[8] ) * (is_round ? SWELL : 1) );
			corners.AddRange( StandInShapes.GetCorners( is_round ? StandInShapes.BALL : StandInShapes.BOX, box ).Select( corner => place.PointToWorld( corner ) ) );
		}

		return StandInShapes.Build( words[0], [(StandInMaterials.Plain( Color.Parse( $"#{words[2]}" ).Value ), corners)] );
	}
}
