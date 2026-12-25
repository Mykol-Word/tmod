using System;

// the animations gmod's player models share, which come from files servers do not send
public sealed class PlayerSequences
{
	// their numbers start after those a model has itself
	private const int FIRST = 1000;

	private readonly Dictionary<int, SequenceInfo> shared;
	private readonly Dictionary<IReadOnlyDictionary<int, SequenceInfo>, Dictionary<int, SequenceInfo>> joined = new();

	// reads the names and activities of a text with one animation on each line
	public PlayerSequences( string text )
	{
		shared = text.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
			.Where( line => !line.StartsWith( '#' ) )
			.Select( line => line.Split( ' ' ) )
			.Select( words => new SequenceInfo( words[0], words[1], 1, 1, true, [] ) )
			.Index()
			.ToDictionary( entry => FIRST + entry.Index, entry => entry.Item );
	}

	// returns a player model's own animations and these
	public IReadOnlyDictionary<int, SequenceInfo> Join( IReadOnlyDictionary<int, SequenceInfo> own )
	{
		if ( own.Count == 0 )
			return shared;

		if ( !joined.TryGetValue( own, out var all ) )
			joined[own] = all = own.Concat( shared.Where( pair => !own.ContainsKey( pair.Key ) ) ).ToDictionary();

		return all;
	}

	// returns true if an animation is one of these and not the model's own
	public bool Has( int sequence )
	{
		return sequence >= FIRST;
	}
}
