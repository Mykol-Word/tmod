using System;
using System.IO;

// the particle systems of addons and maps, by their names
public sealed class ParticleLibrary
{
	private const string MANIFEST = "particles/particles_manifest.txt";
	private const char ALWAYS_LOADED = '!';
	private const int MAX_DEPTH = 8;

	private readonly ClientLua lua;
	private readonly HashSet<string> files = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, ParticleDefinition> systems = new( StringComparer.OrdinalIgnoreCase );
	private bool is_listed;

	public ParticleLibrary( ClientLua lua )
	{
		this.lua = lua;
	}

	// adds every system in a file, which replace those of the same name
	public void Add( string path )
	{
		if ( !files.Add( path ) || lua.Files.Read( path ) is not { } contents )
			return;

		try
		{
			foreach ( var system in PcfFile.Read( contents ) )
			{
				systems[system.Name] = system;
			}
		}
		catch ( InvalidDataException exception )
		{
			lua.Api.ReportMissing( $"particles of {path}, {exception.Message}" );
		}
	}

	// returns a system that can be shown here, or null if it or all of its images are missing
	public ParticleDefinition Find( string name )
	{
		if ( !is_listed )
		{
			is_listed = true;
			AddList( MANIFEST );
			AddList( $"maps/{lua.Client.Map}_particles.txt" );
		}

		return systems.TryGetValue( name, out var system ) && HasImage( system, 0 ) ? system : null;
	}

	private void AddList( string path )
	{
		if ( lua.Files.Read( path ) is not { } contents )
			return;

		var list = KeyValues.Parse( LuaText.Decode( contents ) );

		foreach ( var file in list.Children.SelectMany( entry => entry.Children.Prepend( entry ) ).Where( entry => entry.Value is not null ) )
		{
			Add( file.Value.TrimStart( ALWAYS_LOADED ).Replace( '\\', '/' ) );
		}
	}

	private bool HasImage( ParticleDefinition system, int depth )
	{
		if ( system.Renderers.Any() && !lua.Materials.Find( system.Material ).IsMissing )
			return true;

		return depth < MAX_DEPTH && system.Children.Any( child => HasImage( child.Definition, depth + 1 ) );
	}
}
