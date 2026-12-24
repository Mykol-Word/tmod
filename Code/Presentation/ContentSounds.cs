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
			sounds[path] = sound = Load( path );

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
				return SoundFile.FromMp3( name, contents );

			return path.EndsWith( ".ogg" ) ? SoundFile.FromOgg( name, contents ) : SoundFile.FromWav( name, contents );
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not read sound/{path}: {error.Message}" );
			return null;
		}
	}
}
