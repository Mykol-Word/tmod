using System;
using System.Globalization;

// decides what to show for props whose models are not here
public static class StandInProps
{
	private const string PROPS = "stand_ins/props.txt";
	private const string EXACT = "stand_ins/exact.txt";
	private const string SIZES = "stand_ins/sizes.txt";
	private const string SEATS = "stand_ins/seats.txt";
	private const string HIDDEN = "none";
	private const string UNKNOWN = "";

	// the volume up to which something unknown is shown as a solid box
	private const float MOST_FILLED = 64 * 64 * 64;
	private const string WEAPON = "/w_";
	private const float EXACT_YAW = 270f;

	// what the names of broken off pieces have in them
	private static readonly string[] PIECE_WORDS = ["_chunk", "_gib", "_shard"];

	// a word looked for in gmod's paths, and a shipped model or a shape to show for it
	private sealed record Match( string Word, string Look, float? Yaw );

	private static readonly Lazy<List<Match>> matches = new( () => ReadLines( PROPS ).Select( part => new Match( part[0], part[1], part.Length > 2 ? Number( part[2] ) : null ) ).ToList() );

	// gmod models that sandbox mode has its own copy of
	private static readonly Lazy<Dictionary<string, string>> exact = new( () => ReadLines( EXACT ).ToDictionary( part => part[0], part => part[1] ) );
	private static readonly Lazy<Dictionary<string, BBox>> sizes = new( () => ReadLines( SIZES ).ToDictionary( part => part[0], ReadSize ) );

	private static readonly Lazy<Dictionary<string, List<string>>> pieces = new( () => sizes.Value.Keys.Where( IsPiece ).GroupBy( GetStem ).ToDictionary( group => group.Key, group => group.ToList() ) );

	private static readonly Lazy<Dictionary<string, Transform>> seats = new( () => ReadLines( SEATS ).ToDictionary( part => part[0], part => new Transform( new Vector3( Number( part[1] ), Number( part[2] ), Number( part[3] ) ), Rotation.FromYaw( Number( part[4] ) ) ) ) );

	// returns where the eyes of whoever sits in one of gmod's vehicles are in it, or null if it is not one
	public static Transform? GetSeat( string path )
	{
		return seats.Value.TryGetValue( path.ToLowerInvariant(), out var seat ) ? seat : null;
	}

	// returns a shipped model that resembles the one at a gmod path, or null if only a shape does
	public static string FindModel( string path )
	{
		return Find( path ).Look is { } look && look.EndsWith( ".vmdl" ) ? look : null;
	}

	// returns the size of one of gmod's own models, or null if it is not one
	public static BBox? GetSize( string path )
	{
		return sizes.Value.TryGetValue( path.ToLowerInvariant(), out var size ) ? size : null;
	}

	// returns the part of a model's size that stops things, or null if nothing does
	public static BBox? GetSolid( string path, BBox size )
	{
		var look = Find( path ).Look;
		return StandInPlants.IsPlant( look ) ? StandInPlants.GetTrunk( look, size ) : size;
	}

	// returns the pieces one of gmod's own models breaks into, which are named after it and measured where they are in it
	public static List<string> GetPieces( string path )
	{
		return pieces.Value.GetValueOrDefault( GetStem( path ) ) ?? [];
	}

	// returns the name a piece shares with what it is of, or that of the whole itself
	private static string GetStem( string path )
	{
		var name = path.ToLowerInvariant();
		var end = PIECE_WORDS.Select( word => name.LastIndexOf( word ) ).Max();
		return end > 0 ? name[..end] : name.EndsWith( ".mdl" ) ? name[..^".mdl".Length] : name;
	}

	// returns true for a model that is only a piece of another
	private static bool IsPiece( string path )
	{
		return PIECE_WORDS.Any( word => path.Contains( word, StringComparison.OrdinalIgnoreCase ) );
	}

	// shows something the size of a gmod model under an object, returning null if it is better left out
	public static ModelRenderer Show( GameObject parent, string path, BBox size )
	{
		var match = Find( path );

		if ( match.Look == HIDDEN )
			return null;

		if ( size.Size.IsNearlyZero() )
			size = GetSize( path ) ?? size;

		// something large that is not what it should be must not block the view
		if ( match.Look == UNKNOWN )
			match = match with { Look = size.Size.x * size.Size.y * size.Size.z > MOST_FILLED ? StandInShapes.FRAME : StandInShapes.BOX };

		var target = new GameObject( parent, true, "body" );
		var creature = StandInBodies.Find( path );
		var renderer = creature is not { Parts.Count: > 1 } ? target.AddComponent<ModelRenderer>() : target.AddComponent<SkinnedModelRenderer>();

		// a piece is a plain block of what the whole is made of
		if ( IsPiece( path ) && match.Look.EndsWith( ".vmdl" ) )
		{
			renderer.Model = StandInShapes.Get( StandInShapes.BOX, size, Model.Load( match.Look ).Materials.FirstOrDefault() );
			return renderer;
		}

		if ( !match.Look.EndsWith( ".vmdl" ) )
		{
			renderer.Model = creature?.Model ?? StandInShapes.Get( match.Look, size, StandInMaterials.For( path ) );
			return renderer;
		}

		renderer.Model = Model.Load( match.Look );
		target.LocalTransform = Fit( renderer.Model.Bounds, size, match.Yaw );
		return renderer;
	}

	private static Match Find( string path )
	{
		path = path.ToLowerInvariant();

		if ( exact.Value.TryGetValue( path, out var model ) )
			return new Match( path, model, EXACT_YAW );

		if ( matches.Value.Find( match => path.Contains( match.Word ) ) is { } found )
			return found;

		if ( path.Contains( WEAPON ) && StandIn.ForWeapon( "", path ) is { } weapon )
			return new Match( path, weapon.WorldModel.ResourcePath, null );

		return new Match( "", UNKNOWN, null );
	}

	// returns where to put a model so that it fills a box, turned the way that stretches it least
	private static Transform Fit( BBox model, BBox box, float? yaw )
	{
		var wanted = box.Size;
		var is_turned = Stretch( wanted.x, model.Size.y ) + Stretch( wanted.y, model.Size.x ) < Stretch( wanted.x, model.Size.x ) + Stretch( wanted.y, model.Size.y );
		var rotation = Rotation.FromYaw( yaw ?? (is_turned ? 90 : 0) );

		if ( MathF.Abs( rotation.Forward.y ) > 0.5f )
			wanted = new Vector3( wanted.y, wanted.x, wanted.z );

		var scale = new Vector3( Ratio( wanted.x, model.Size.x ), Ratio( wanted.y, model.Size.y ), Ratio( wanted.z, model.Size.z ) );
		return new Transform( box.Center - rotation * (model.Center * scale), rotation, scale );
	}

	// returns how far from its own length a side has to be stretched or squashed
	private static float Stretch( float wanted, float actual )
	{
		return MathF.Abs( MathF.Log( Ratio( wanted, actual ) ) );
	}

	// returns how much to stretch one side by, leaving sides without a size alone
	private static float Ratio( float wanted, float actual )
	{
		return wanted > 0 && actual > 0 ? wanted / actual : 1;
	}

	private static BBox ReadSize( string[] part )
	{
		var numbers = part.Skip( 1 ).Select( Number ).ToArray();
		return new BBox( new Vector3( numbers[0], numbers[1], numbers[2] ), new Vector3( numbers[3], numbers[4], numbers[5] ) );
	}

	private static float Number( string text )
	{
		return float.Parse( text, CultureInfo.InvariantCulture );
	}

	// returns the words of each line that is not a note
	private static IEnumerable<string[]> ReadLines( string file )
	{
		return FileSystem.Mounted.ReadAllText( file ).Split( '\n' ).Select( line => line.Trim() ).Where( line => line != "" && !line.StartsWith( '#' ) ).Select( line => line.Split( ' ' ) );
	}
}
