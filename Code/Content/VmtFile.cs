using System;
using System.Globalization;
using System.IO;
using System.Text;

// a source engine material, with patches of other materials already applied
public sealed class VmtFile
{
	// what is true of the hardware everyone has today, among what settings can ask for
	private static readonly HashSet<string> HARDWARE = new( StringComparer.OrdinalIgnoreCase ) { "hdr" };

	private const int MAX_PATCHES = 8;

	private readonly Dictionary<string, string> values = new( StringComparer.OrdinalIgnoreCase );

	public string Shader { get; private set; } = "";

	// every setting by its name
	public IReadOnlyDictionary<string, string> Values => values;

	// what changes the material while it is on show, as blocks of settings
	public IReadOnlyList<KeyValues> Proxies { get; private set; } = [];

	// returns a material by its path without folder or ending, or null if nothing provides it
	public static VmtFile Load( string name, ContentFiles files )
	{
		return Load( $"materials/{name}.vmt", files, 0 );
	}

	private static VmtFile Load( string path, ContentFiles files, int depth )
	{
		if ( depth > MAX_PATCHES || files.Read( path ) is not { } contents )
			return null;

		if ( KeyValues.Parse( Encoding.UTF8.GetString( contents ) ).Children.Find( child => child.Value is null ) is not { } root )
			throw new InvalidDataException( $"{path} has no shader" );

		if ( !root.Name.Equals( "patch", StringComparison.OrdinalIgnoreCase ) )
		{
			var material = new VmtFile { Shader = root.Name.ToLowerInvariant() };
			material.Take( root );
			return material;
		}

		var patched = Load( root.Get( "include" ), files, depth + 1 );

		foreach ( var change in root.Children.Where( child => child.Value is null ) )
		{
			patched?.Take( change );
		}

		return patched;
	}

	// returns a setting's text, or a fallback
	public string Get( string name, string fallback = "" )
	{
		return values.GetValueOrDefault( name, fallback );
	}

	// returns true for settings that are on
	public bool Is( string name )
	{
		return GetNumber( name, 0 ) != 0;
	}

	public float GetNumber( string name, float fallback )
	{
		return GetNumbers( name ) is { Length: > 0 } numbers ? numbers[0] : fallback;
	}

	// returns the numbers of a setting like [1 0.5 0], with {255 128 0} scaled to match
	public float[] GetNumbers( string name )
	{
		var text = Get( name );
		var scale = text.TrimStart().StartsWith( '{' ) ? 1 / 255f : 1;

		return text.Split( [' ', '\t', '[', ']', '{', '}'], StringSplitOptions.RemoveEmptyEntries )
			.Select( part => float.TryParse( part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) ? number * scale : 0 )
			.ToArray();
	}

	// returns the path of a texture setting as it is under materials, or null if it is not set
	public string GetTexture( string name )
	{
		var path = Get( name ).Replace( '\\', '/' ).Trim().TrimStart( '/' ).ToLowerInvariant();

		if ( path.EndsWith( ".vtf" ) )
			path = path[..^4];

		return path == "" ? null : path;
	}

	// takes over a block's settings, including those for the hardware everyone has today
	private void Take( KeyValues block )
	{
		if ( block.Find( "Proxies" ) is { Value: null } proxies )
			Proxies = proxies.Children.Where( child => child.Value is null ).ToList();

		foreach ( var child in block.Children )
		{
			if ( child.Value is not null )
				TakeSetting( child );
		}

		foreach ( var child in block.Children )
		{
			if ( child.Value is null && (child.Name.StartsWith( ">=" ) || child.Name.Contains( "dx90", StringComparison.OrdinalIgnoreCase ) && !child.Name.StartsWith( '<' )) )
				Take( child );
		}
	}

	// takes over a setting, unless it is only for hardware we are not like, as in "lowfill?$depthblend"
	private void TakeSetting( KeyValues setting )
	{
		var parts = setting.Name.Split( '?', 2 );
		var is_not = parts[0].StartsWith( '!' );

		if ( parts.Length == 1 )
			values[setting.Name] = setting.Value;
		else if ( HARDWARE.Contains( parts[0].TrimStart( '!' ) ) != is_not )
			values[parts[1]] = setting.Value;
	}
}
