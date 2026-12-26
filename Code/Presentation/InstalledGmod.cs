using System;
using System.Threading.Tasks;
using Sandbox.Mounting;

// gmod's own content out of an installed copy, which s&box reads by itself; without one, what we ship stands in
public static class InstalledGmod
{
	private const string GAME = "gmod";
	private const string MATERIALS = "materials/";
	private const string ERROR_SHADER = "shaders/error.shader";

	private static BaseGameMount mount;
	private static Task opening;

	private static bool IsOpen => PlayerSettings.UsesInstalledGmod && mount is { IsMounted: true };

	// true if there is a copy on this computer
	public static bool IsInstalled => Directory.Get( GAME ) is { IsInstalled: true };

	// gets the content ready, which takes a few seconds the first time
	public static Task Open()
	{
		return opening ??= Mount();
	}

	// returns true if it has a model by gmod's path
	public static bool HasModel( string path )
	{
		return Has( $"{path}.vmdl" );
	}

	// returns a model by gmod's path, or null
	public static Model LoadModel( string path )
	{
		return HasModel( path ) && Model.Load( GetAddress( $"{path}.vmdl" ) ) is { IsError: false } model ? model : null;
	}

	// returns a texture by its path under materials, or null
	public static Texture FindTexture( string name )
	{
		return Has( $"materials/{name}.vtf.vtex" ) ? Texture.Load( GetAddress( $"materials/{name}.vtf.vtex" ), false ) : null;
	}

	// returns a material by its path under materials, as s&box made it, or null
	public static Material FindMaterial( string name )
	{
		return Has( $"materials/{name}.vmt.vmat" ) && Material.Load( GetAddress( $"materials/{name}.vmt.vmat" ) ) is { } material && material.ShaderName != ERROR_SHADER ? material : null;
	}

	// returns the path under materials of a material of an installed gmod
	public static string GetMaterialName( Material material )
	{
		var start = material.Name.IndexOf( MATERIALS, StringComparison.OrdinalIgnoreCase );
		return (start < 0 ? material.Name : material.Name[(start + MATERIALS.Length)..]).Split( '.' )[0];
	}

	// returns a sound by its path under sound, or null
	public static SoundFile FindSound( string path )
	{
		return Has( $"sound/{path}.vsnd" ) ? SoundFile.Load( GetAddress( $"sound/{path}.vsnd" ) ) : null;
	}

	private static bool Has( string path )
	{
		return IsOpen && mount.GetByPath( GetAddress( path ) ) is not null;
	}

	private static string GetAddress( string path )
	{
		return $"mount://{GAME}/{path}";
	}

	private static async Task Mount()
	{
		if ( !PlayerSettings.UsesInstalledGmod || !IsInstalled )
			return;

		try
		{
			mount = await Directory.Mount( GAME );
			await mount.PrepareAsync();
		}
		catch ( Exception error )
		{
			Log.Warning( $"could not use the installed gmod: {error.Message}" );
		}
	}
}
