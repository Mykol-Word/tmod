using System;

// plays what the place the player is in sounds like, which the server picks by number
public sealed class SoundscapeView : Component
{
	private const string INDEX = "m_audio.soundscapeIndex";
	private const float FADE_SECONDS = 3;
	private const float RANDOM_DISTANCE = 36;
	private const int PLACES = 8;
	private const int MAX_DEPTH = 8;
	private const int MAX_LAYERS = 64;

	private sealed class Playing
	{
		public SoundscapeLayer Layer { get; init; }
		public float Scale { get; init; }

		// which of the map's places it comes from, or null if it is all around
		public int? Place { get; init; }
		public SoundHandle Handle { get; set; }
		public float Volume { get; set; }
		public RealTimeUntil Next { get; set; }
		public bool IsLeaving { get; set; }
		public float Loudness { get; set; }
	}

	private readonly List<Playing> layers = new();
	private readonly HashSet<string> logged = new();
	private List<Soundscape> known;
	private int shown = -1;

	public WorldView World { get; set; }

	protected override void OnUpdate()
	{
		if ( World.Client.Player is not { } player )
			return;

		if ( player.GetInt( INDEX ) is var index && index != shown )
			Change( index );

		foreach ( var layer in layers )
		{
			layer.Loudness = layer.Loudness.Approach( layer.IsLeaving ? 0 : 1, Time.Delta / FADE_SECONDS );

			if ( !layer.IsLeaving && layer.Layer.Wait is { } wait && layer.Next )
			{
				Start( layer );
				layer.Next = Pick( wait );
			}

			if ( layer.Handle.IsValid() )
				layer.Handle.Volume = layer.Volume * layer.Loudness;
		}

		foreach ( var layer in layers.Where( layer => layer.IsLeaving && layer.Loudness <= 0 ).ToList() )
		{
			layer.Handle?.Stop();
			layers.Remove( layer );
		}
	}

	protected override void OnDestroy()
	{
		foreach ( var layer in layers )
		{
			layer.Handle?.Stop();
		}
	}

	// fades to another soundscape
	private void Change( int index )
	{
		shown = index;
		known ??= [.. StandInAmbience.Soundscapes, .. ReadOwn()];

		foreach ( var layer in layers )
		{
			layer.IsLeaving = true;
		}

		if ( index < 0 || index >= known.Count )
			LogOnce( $"soundscape {index} is not known" );
		else
			Add( known[index], 1, 0, null, null, 0 );
	}

	// returns the soundscapes the map brings, which are numbered after gmod's
	private List<Soundscape> ReadOwn()
	{
		var path = $"scripts/soundscapes_{World.Client.Map}.txt";

		try
		{
			return World.Content.Files.Read( path ) is { } script ? Soundscape.ReadAll( System.Text.Encoding.UTF8.GetString( script ) ) : [];
		}
		catch ( System.IO.InvalidDataException error )
		{
			Log.Warning( $"could not read {path}: {error.Message}" );
			return [];
		}
	}

	// starts the layers of a soundscape and of those it is made up of, where everything or what has no place may come from one of the map's places
	private void Add( Soundscape soundscape, float scale, int start, int? everything, int? ambient, int depth )
	{
		foreach ( var layer in soundscape.Layers.Where( layer => layer.Waves.Count > 0 ) )
		{
			if ( layers.Count >= MAX_LAYERS )
				return;

			var place = layer.Place is null ? ambient : everything ?? start + layer.Place;

			// what belongs to a place that this part of the map does not have is not heard
			if ( place is { } number && !HasPlace( number ) )
				continue;

			var playing = new Playing { Layer = layer, Scale = scale, Place = place, Next = layer.Wait is { } wait ? Pick( wait ) : 0 };
			layers.Add( playing );

			if ( layer.Wait is null )
				Start( playing );
		}

		foreach ( var part in soundscape.Parts )
		{
			if ( depth >= MAX_DEPTH || known.Find( other => other.Name.Equals( part.Name, StringComparison.OrdinalIgnoreCase ) ) is not { } found )
				continue;

			var place = everything ?? start + part.Place;
			Add( found, scale * Pick( part.Volume ), start + part.Start, place, ambient ?? place ?? start + part.AmbientPlace, depth + 1 );
		}
	}

	// returns true if the server says where one of the map's places for sounds is
	private bool HasPlace( int place )
	{
		return place is >= 0 and < PLACES && (World.Client.Player.GetInt( "m_audio.localBits" ) & 1 << place) != 0;
	}

	private void Start( Playing playing )
	{
		var layer = playing.Layer;
		playing.Handle?.Stop();
		playing.Handle = Open( Random.Shared.FromList( layer.Waves.ToList() ), layer.Wait is null );

		if ( !playing.Handle.IsValid() )
			return;

		playing.Volume = playing.Handle.Volume * Pick( layer.Volume ) * playing.Scale;
		playing.Handle.Volume = playing.Volume * playing.Loudness;
		playing.Handle.Pitch *= Pick( layer.Pitch );
		var place = FindPlace( playing );
		SoundView.SetReach( playing.Handle, place is null ? 0 : layer.Level );
		playing.Handle.Position = place ?? Scene.Camera.WorldPosition;
	}

	// returns where a layer comes from, or null if it is all around
	private Vector3? FindPlace( Playing playing )
	{
		if ( playing.Place is { } place )
			return World.Client.Player.GetVector( $"m_audio.localSound[{place}]" );

		if ( playing.Layer.IsAnywhere )
			return Scene.Camera.WorldPosition + Rotation.FromYaw( Random.Shared.Float( 0, 360 ) ).Forward * RANDOM_DISTANCE;

		return null;
	}

	// plays one of a layer's sounds, or what is made to stand in for them
	private SoundHandle Open( string wave, bool is_looping )
	{
		var path = ContentSounds.Clean( wave );

		if ( World.Content.Sounds.Find( path ) is { } file )
			return Sound.PlayFile( file );

		if ( StandInAmbience.Find( path, is_looping ) is { } made )
			return Sound.PlayFile( made );

		if ( !StandInSounds.Has( path ) )
			LogOnce( $"sound neither provided nor substituted: {path}" );

		return StandInSounds.Play( path );
	}

	private static float Pick( (float Least, float Most) range )
	{
		return Random.Shared.Float( range.Least, range.Most );
	}

	private void LogOnce( string text )
	{
		if ( logged.Add( text ) )
			Log.Info( text );
	}
}
