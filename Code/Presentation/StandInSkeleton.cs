using System;

// what gmod's own people are made of, for when their models are not here
public sealed record StandInSkeleton( IReadOnlyList<string> Bones, IReadOnlyList<string> Attachments, IReadOnlyList<int> Solids )
{
	private const string FILE = "stand_ins/skeletons.txt";
	private const string USUAL = "models/player/kleiner.mdl";
	private const string PREFIX = "ValveBiped.Bip01_";

	private static readonly Lazy<Dictionary<string, StandInSkeleton>> all = new( Read );

	// returns the skeleton of one of gmod's own people, or null if a model is not one
	public static StandInSkeleton Find( string path )
	{
		return all.Value.GetValueOrDefault( path );
	}

	// returns the skeleton of one of gmod's own people, or the one most of them have
	public static StandInSkeleton FindOrUsual( string path )
	{
		return Find( path ) ?? Find( USUAL );
	}

	private static Dictionary<string, StandInSkeleton> Read()
	{
		var found = new Dictionary<string, StandInSkeleton>( StringComparer.OrdinalIgnoreCase );

		foreach ( var block in FileSystem.Mounted.ReadAllText( FILE ).Replace( "\r", "" ).Split( "\n\n" ) )
		{
			var lines = block.Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Where( line => !line.StartsWith( '#' ) ).Select( line => line.Split( ' ' ) ).ToDictionary( words => words[0], words => words[1..] );
			var skeleton = new StandInSkeleton(
				lines.GetValueOrDefault( "bones", [] ).Select( name => name.Replace( "@", PREFIX ) ).ToList(),
				lines.GetValueOrDefault( "attachments", [] ),
				lines.GetValueOrDefault( "solids", [] ).Select( int.Parse ).ToList() );

			foreach ( var model in lines.GetValueOrDefault( "models", [] ) )
			{
				found[model] = skeleton;
			}
		}

		return found;
	}
}
