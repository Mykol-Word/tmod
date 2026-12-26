using System;

// loads the sounds that servers and their addons provide
public sealed class ContentSounds
{
	// marks the source engine puts before a path to say how it is played
	private static readonly char[] MARKS = { '*', '#', '@', '>', '<', '^', ')', '(', '}', '$', '!', '?', '&', '~', '`', '+', '%' };

	private readonly ContentFiles files;
	private readonly Dictionary<string, SoundFile> sounds = new();

	public ContentSounds( ContentFiles files )
	{
		this.files = files;
	}

	// returns a sound's path without the marks before it
	public static string Clean( string name )
	{
		return name.TrimStart( MARKS ).Replace( '\\', '/' ).ToLowerInvariant();
	}

	// returns a sound by its path under sound, or null if its file is not here
	public SoundFile Find( string path )
	{
		if ( !sounds.TryGetValue( path, out var sound ) )
			sounds[path] = sound = Load( path ) ?? (InstalledGmod.FindSound( path ) is { } installed ? Prepare( installed ) : null);

		return sound;
	}

	// adds a sound made of samples, unless there already is one by its name
	public void Add( string name, short[] samples, int rate, int loop_start )
	{
		var path = Clean( name );

		if ( sounds.GetValueOrDefault( path ) is not null )
			return;

		var bytes = new byte[samples.Length * sizeof( short )];
		Buffer.BlockCopy( samples, 0, bytes, 0, bytes.Length );
		sounds[path] = Prepare( SoundFile.FromPcm( $"gmod/{Crc32.Compute( bytes ):x8}/{path}.wav", bytes, new SoundFile.PcmOptions { Channels = 1, Rate = (uint)rate, Bits = 16, Loop = loop_start >= 0, LoopStart = loop_start } ) );
	}

	// returns a sound whose length is known, which the engine only finds out by loading it
	private static SoundFile Prepare( SoundFile sound )
	{
		_ = sound.LoadAsync();
		return sound;
	}

	private SoundFile Load( string path )
	{
		if ( files.Read( $"sound/{path}" ) is not { } contents )
			return null;

		// the engine keeps sounds by name, and servers can have different ones with the same path
		var name = $"gmod/{Crc32.Compute( contents ):x8}/{path}";

		try
		{
			if ( path.EndsWith( ".mp3" ) )
				return Prepare( SoundFile.FromMp3( name, contents ) );

			return Prepare( path.EndsWith( ".ogg" ) ? SoundFile.FromOgg( name, contents ) : SoundFile.FromWav( name, contents ) );
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not read sound/{path}: {error.Message}" );
			return null;
		}
	}
}
