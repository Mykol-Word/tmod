using System;
using System.IO;
using System.Threading.Tasks;

// gmod's functions that get addons from the workshop while playing
public sealed class AddonApi : IContentSource
{
	private const string FOLDER = "cache/workshop";
	private const string DATA = "data/";
	private const int TIMEOUT = 60;
	private const string LISTING = "steamworks.GetList";

	private readonly ClientLua lua;
	private readonly Dictionary<string, GmaArchive> fetched = new();
	private readonly Dictionary<string, string> pictures = new();
	private readonly Dictionary<string, byte[]> files = new();

	public IEnumerable<string> Files => files.Keys;

	public AddonApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		api.Add( "steamworks.DownloadUGC", call =>
		{
			_ = Fetch( ServiceApi.ReadId( call ), call[2] );
			return call.Return();
		} );
		api.Add( "steamworks.Download", call =>
		{
			_ = FetchPicture( ServiceApi.ReadId( call ).ToString(), call[3] );
			return call.Return();
		} );
		api.Add( LISTING, call =>
		{
			api.ReportMissing( LISTING );
			var tell = call[7];

			// scripts wait for an answer even if there is nothing to give
			if ( !tell.IsNil )
				lua.RunLater( () => lua.Call( tell, LuaValue.Nil ) );

			return call.Return();
		} );
		api.Add( "game.MountGMA", Mount );
	}

	// remembers where the picture of a workshop item is, which scripts then ask for by a number
	public void AddPicture( string id, string address )
	{
		if ( id.Length > 0 && address.Length > 0 )
			pictures[id] = address;
	}

	public bool Contains( string path )
	{
		return files.ContainsKey( path );
	}

	public byte[] Read( string path )
	{
		return files[path];
	}

	// closes the addons that no script used
	public void Close()
	{
		foreach ( var addon in fetched.Values )
		{
			addon.Dispose();
		}

		fetched.Clear();
	}

	private async Task Fetch( ulong id, LuaValue tell )
	{
		GmaArchive addon = null;

		try
		{
			addon = await lua.FetchAddon( id );
		}
		catch ( Exception error )
		{
			lua.Warn( $"could not get workshop addon {id}: {error.Message}" );
		}

		lua.RunLater( () =>
		{
			if ( addon is null )
			{
				lua.Call( tell, LuaValue.Nil, LuaValue.Nil );
				return;
			}

			var path = $"{FOLDER}/{id}.gma";

			if ( fetched.Remove( path, out var old ) )
				old.Dispose();

			fetched[path] = addon;
			var file = new LuaFile( addon.ReadAll() ) { Path = path, Meta = lua.Api.GetClass( "File" ) };
			lua.Call( tell, path, file );
			file.IsOpen = false;
		} );
	}

	private async Task FetchPicture( string id, LuaValue tell )
	{
		var answer = pictures.TryGetValue( id, out var address ) ? await lua.Fetch( new WebRequest( address, "GET" ) { Timeout = TimeSpan.FromSeconds( TIMEOUT ) } ) : null;

		lua.RunLater( () =>
		{
			if ( answer is not { Body.Length: > 0, Code: >= 200 and < 300 } )
			{
				lua.Call( tell, LuaValue.Nil );
				return;
			}

			var path = $"cache/{id}.cache";
			if ( files.Count == 0 )
				lua.Files.Add( this );

			files[path] = answer.Body;
			lua.Call( tell, path );
		} );
	}

	// adds what is in an addon to the files scripts and models are read from
	private int Mount( LuaCall call )
	{
		var path = call.String( 1 );

		try
		{
			if ( Open( path.Replace( '\\', '/' ).ToLowerInvariant() ) is not { } addon )
				return call.Return( LuaValue.False );

			var names = new LuaTable();

			foreach ( var name in addon.Files )
			{
				names.Add( name );
			}

			lua.Files.Add( addon );
			return call.Return( LuaValue.True, names );
		}
		catch ( Exception error ) when ( error is InvalidDataException or EndOfStreamException )
		{
			lua.Warn( $"could not mount {path}: {error.Message}" );
			return call.Return( LuaValue.False );
		}
	}

	// returns an addon that was fetched or that a script saved itself, or null if there is none
	private GmaArchive Open( string path )
	{
		if ( fetched.Remove( path, out var addon ) )
			return addon;

		return path.StartsWith( DATA ) && FileApi.Read( lua, path[DATA.Length..], "DATA" ) is { } contents ? new GmaArchive( new MemoryStream( contents ) ) : null;
	}
}
