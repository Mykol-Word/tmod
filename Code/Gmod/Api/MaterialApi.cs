using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using Vector = System.Numerics.Vector3;

// gmod's materials and textures
public sealed class MaterialApi
{
	private const int MATERIAL_ID = 21;
	private const int TEXTURE_ID = 25;
	private const string IMAGE = "$basetexture";
	private const string ERROR = "___error";
	private const string SPRITE = "sprite";
	private const string SPRITE_FOLDER = "sprites/";
	private const int ERROR_SIZE = 32;
	private const int SCREEN_TARGET = -1;
	private const int MAX_TARGET = 4096;
	private const int PNG_SIZE_OFFSET = 16;

	private static readonly string[] IMAGE_TYPES = [".png", ".jpg", ".jpeg", ".gif", ".tga", ".cache"];
	private static readonly string[] SCREEN_TARGETS = ["ScreenEffectTexture", "SuperFPTex", "SuperFPTex2", "BloomTex0", "BloomTex1", "MoBlurTex0", "MoBlurTex1", "MorphTex0", "MorphTex1", "PowerOfTwoTexture", "RefractTexture", "SmallTex0", "SmallTex1", "FullScreenDepthTexture", "ResolvedFullFrameDepth"];

	private readonly ClientLua lua;
	private readonly Dictionary<string, LuaMaterial> materials = new( StringComparer.OrdinalIgnoreCase );

	// the names materials are kept by, for each way they were asked for
	private readonly Dictionary<string, string> names = new();
	private readonly Dictionary<string, LuaTexture> textures = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, SpriteSheet> sheets = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, (string Image, string[] Settings)> stock = new();
	private readonly LuaTexture missing;

	public MaterialApi( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		api.AddClass( "IMaterial", MATERIAL_ID );
		api.AddClass( "ITexture", TEXTURE_ID );
		missing = new LuaTexture { Name = ERROR, Width = ERROR_SIZE, Height = ERROR_SIZE, IsMissing = true, Meta = api.GetClass( "ITexture" ) };

		api.Add( "Global.Material", call =>
		{
			var start = lua.RealTime;
			return call.Return( Find( call.String( 1 ) ), lua.RealTime - start );
		} );
		api.Add( "Global.AddonMaterial", call => call.Return( Find( call.String( 1 ) ) ) );
		api.Add( "Global.CreateMaterial", Create );
		api.Add( "Global.GetRenderTarget", call => call.Return( FindTarget( call.String( 1 ), call.Integer( 2, SCREEN_TARGET ), call.Integer( 3, SCREEN_TARGET ) ) ) );
		api.Add( "Global.GetRenderTargetEx", call => call.Return( FindTarget( call.String( 1 ), call.Integer( 2 ), call.Integer( 3 ) ) ) );

		foreach ( var name in SCREEN_TARGETS )
		{
			api.Add( $"render.Get{name}", call => call.Return( FindTarget( $"_rt_{name}", SCREEN_TARGET, SCREEN_TARGET ) ) );
		}

		AddMaterialClass( api );
		AddTextureClass( api );
	}

	// takes in which of our images stand for gmod's own, from lines of a material, an image and settings, which are on without a number
	public void AddStock( string text )
	{
		foreach ( var line in text.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.Trim().Split( ' ' );
			stock[parts[0]] = (parts[1], parts[2..]);
		}
	}

	// returns true if a material by gmod's path is the server's or one we have a picture for
	public bool Has( string path )
	{
		var name = Clean( path );
		return stock.ContainsKey( name ) || lua.Files.Contains( $"materials/{name}.vmt" ) || FindSize( name ) is not null;
	}

	// returns a material by gmod's path, which is gmod's error material if there is none
	public LuaMaterial Find( string path )
	{
		if ( !names.TryGetValue( path, out var name ) )
			names[path] = name = Clean( path );

		if ( materials.TryGetValue( name, out var known ) )
			return known;

		return materials[name] = Load( name );
	}

	// returns a material by its full path if lua chose its image, or null
	public LuaMaterial FindRepainted( string name )
	{
		return materials.TryGetValue( name, out var known ) && known.IsRepainted ? known : null;
	}

	// returns a texture by its path under materials
	public LuaTexture FindTexture( string path )
	{
		var name = Clean( path );

		if ( textures.TryGetValue( name, out var known ) )
			return known;

		return textures[name] = FindSize( name ) is { } size ? new LuaTexture { Name = name, Width = size.Width, Height = size.Height, Meta = lua.Api.GetClass( "ITexture" ) } : new LuaTexture { Name = missing.Name, Width = missing.Width, Height = missing.Height, IsMissing = true, Wanted = name, Meta = missing.Meta };
	}

	// returns the texture that says how a material bends light
	public LuaTexture FindBump( LuaMaterial material )
	{
		return FindTexture( material.Values.GetValueOrDefault( "$normalmap" ).String?.Text ?? "" );
	}

	// returns the animations laid out in a texture, or null if it is just one picture
	public SpriteSheet FindSheet( LuaTexture texture )
	{
		if ( texture is null || texture.IsMissing || lua.Files.Read( $"materials/{texture.Name}.vtf" ) is not { } contents )
			return null;

		if ( !sheets.TryGetValue( texture.Name, out var sheet ) )
			sheets[texture.Name] = sheet = new VtfFile( contents ).Sheet;

		return sheet;
	}

	// returns a texture lua can draw on, making it the first time
	private LuaTexture FindTarget( string path, int width, int height )
	{
		var name = Path.ChangeExtension( Clean( path ), null );

		if ( textures.TryGetValue( name, out var known ) && known.IsTarget )
			return known;

		return textures[name] = new LuaTexture
		{
			Name = name,
			Width = width <= 0 ? lua.Screen.Width : Math.Min( width, MAX_TARGET ),
			Height = height <= 0 ? lua.Screen.Height : Math.Min( height, MAX_TARGET ),
			IsTarget = true,
			Meta = lua.Api.GetClass( "ITexture" )
		};
	}

	// returns a path as gmod compares them, without materials/ and .vmt, or the .spr maps still call sprites by
	private static string Clean( string path )
	{
		var name = path.Replace( '\\', '/' ).TrimStart( '/' ).ToLowerInvariant();

		while ( name.Contains( "//" ) )
		{
			name = name.Replace( "//", "/" );
		}

		if ( name.StartsWith( "materials/" ) )
			name = name["materials/".Length..];

		return name.EndsWith( ".vmt" ) || name.EndsWith( ".vtf" ) || name.EndsWith( ".spr" ) ? name[..^4] : name;
	}

	private LuaMaterial Load( string name )
	{
		var meta = lua.Api.GetClass( "IMaterial" );

		if ( IMAGE_TYPES.Any( name.EndsWith ) )
		{
			var image = FindTexture( name );
			var shown = new LuaMaterial { Name = Path.ChangeExtension( name, null ), IsMissing = image.IsMissing, Meta = meta };
			shown.Values[IMAGE] = image;
			shown.Values["$translucent"] = 1;
			return shown;
		}

		if ( ReadVmt( name ) is { } file )
		{
			var loaded = new LuaMaterial { Name = name, Shader = file.Shader, Proxies = file.Proxies, Meta = meta };

			foreach ( var (key, value) in file.Values )
			{
				loaded.Values[key.ToLowerInvariant()] = value;
			}

			loaded.Values[IMAGE] = FindTexture( file.GetTexture( IMAGE ) ?? "" );
			return loaded;
		}

		// the game's own images need no settings
		var known = stock.GetValueOrDefault( name );
		var texture = FindTexture( name );

		if ( texture.IsMissing && known.Image is not null )
			texture = FindTexture( known.Image );

		var material = new LuaMaterial { Name = texture.IsMissing ? ERROR : name, IsMissing = texture.IsMissing, Meta = meta };

		var settings = lua.Screen.FindLook( name ) ?? known.Settings;

		// an installed gmod gives only the image of those that are drawn by their render mode
		if ( known.Settings?.Contains( SPRITE ) == true || settings is null && name.StartsWith( SPRITE_FOLDER ) )
			material.Shader = SPRITE;

		material.Values[IMAGE] = texture;

		foreach ( var setting in settings ?? [] )
		{
			var parts = setting.Split( '=' );
			material.Values[$"${parts[0]}"] = parts.Length > 1 ? double.Parse( parts[1], CultureInfo.InvariantCulture ) : 1;
		}

		if ( texture.IsMissing && name.Length > 0 )
			lua.Api.ReportMissing( $"material {name}" );

		return material;
	}

	private VmtFile ReadVmt( string name )
	{
		try
		{
			return VmtFile.Load( name, lua.Files );
		}
		catch ( InvalidDataException )
		{
			return null;
		}
	}

	// returns the size of an image from the start of its file, or null if there is none
	private (int Width, int Height)? FindSize( string name )
	{
		if ( name.Length == 0 )
			return null;

		var is_image = IMAGE_TYPES.Any( name.EndsWith );
		var contents = is_image ? ReadImage( name ) : lua.Files.Read( $"materials/{name}.vtf" );

		if ( contents is null )
			return lua.Screen.FindImage( name );

		if ( is_image )
			return ReadImageSize( contents );

		try
		{
			var file = new VtfFile( contents );
			return (file.Width, file.Height);
		}
		catch ( InvalidDataException )
		{
			return null;
		}
	}

	// returns the file of an image, which may also be one lua wrote
	public byte[] ReadImage( string name )
	{
		if ( name.StartsWith( "data/" ) || name.StartsWith( "../data/" ) )
			return lua.Data.Read( name[(name.IndexOf( "data/" ) + "data/".Length)..] );

		return lua.Files.Read( $"materials/{name}" ) ?? FileApi.Read( lua, name, "GAME" );
	}

	private static (int Width, int Height)? ReadImageSize( ReadOnlySpan<byte> data )
	{
		if ( data.Length > PNG_SIZE_OFFSET + 8 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G' )
			return (BinaryPrimitives.ReadInt32BigEndian( data[PNG_SIZE_OFFSET..] ), BinaryPrimitives.ReadInt32BigEndian( data[(PNG_SIZE_OFFSET + 4)..] ));

		if ( data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8 )
			return null;

		// a jpg is a row of blocks, one of which starts the image and holds its size
		for ( var at = 2; at + 9 < data.Length && data[at] == 0xFF; at += 2 + BinaryPrimitives.ReadUInt16BigEndian( data[(at + 2)..] ) )
		{
			if ( data[at + 1] is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC) )
				return (BinaryPrimitives.ReadUInt16BigEndian( data[(at + 7)..] ), BinaryPrimitives.ReadUInt16BigEndian( data[(at + 5)..] ));
		}

		return null;
	}

	private int Create( LuaCall call )
	{
		var name = "!" + call.String( 1 ).ToLowerInvariant();

		if ( materials.TryGetValue( name, out var known ) )
			return call.Return( known );

		var material = new LuaMaterial { Name = call.String( 1 ), Shader = call.String( 2 ), Meta = lua.Api.GetClass( "IMaterial" ) };
		var settings = call.Table( 3 );
		var key = LuaValue.Nil;

		while ( settings.Next( ref key, out var value ) )
		{
			if ( key.String is { } setting && value.Table is null )
				material.Values[setting.Text.ToLowerInvariant()] = value;
		}

		material.Values[IMAGE] = FindTexture( material.Values.GetValueOrDefault( IMAGE ).String?.Text ?? "" );
		return call.Return( materials[name] = material );
	}

	private void AddMaterialClass( LuaApi api )
	{
		void Get( string name, Func<LuaMaterial, LuaValue> get )
		{
			api.Add( $"IMaterial:{name}", call => call.Return( get( call.Object<LuaMaterial>( 1, "IMaterial" ) ) ) );
		}

		void AddSetter( string name, Func<LuaCall, LuaValue> read )
		{
			api.Add( $"IMaterial:{name}", call =>
			{
				var material = call.Object<LuaMaterial>( 1, "IMaterial" );
				var setting = call.String( 2 ).ToLowerInvariant();
				var value = read( call );

				if ( material.Values.GetValueOrDefault( setting ).Equals( value ) )
					return call.Return();

				material.Values[setting] = value;
				material.IsRepainted |= setting == IMAGE;
				material.Shown = null;
				return call.Return();
			} );
		}

		void AddGetter( string name, Func<LuaValue, LuaValue> convert )
		{
			api.Add( $"IMaterial:{name}", call =>
			{
				var material = call.Object<LuaMaterial>( 1, "IMaterial" );
				return call.Return( material.Values.TryGetValue( call.String( 2 ).ToLowerInvariant(), out var value ) ? convert( value ) : LuaValue.Nil );
			} );
		}

		Get( "GetName", material => material.Name );
		Get( "GetShader", material => material.Shader );
		Get( "IsError", material => material.IsMissing );
		Get( "Width", material => material.Texture?.Width ?? ERROR_SIZE );
		Get( "Height", material => material.Texture?.Height ?? ERROR_SIZE );
		Get( "__tostring", material => $"Material [{material.Name}]" );
		Get( "Recompute", _ => default );
		Get( "GetKeyValues", material =>
		{
			var table = new LuaTable();

			foreach ( var (key, value) in material.Values )
			{
				table[key] = value;
			}

			return table;
		} );

		AddGetter( "GetTexture", value => value.Reference is LuaTexture ? value : value.String is { } path ? FindTexture( path.Text ) : LuaValue.Nil );
		AddGetter( "GetFloat", value => value.TryNumber( out var number ) ? number : LuaValue.Nil );
		AddGetter( "GetInt", value => value.TryNumber( out var number ) ? Math.Truncate( number ) : LuaValue.Nil );
		AddGetter( "GetString", value => value.Reference is LuaTexture texture ? texture.Name : value.IsNumber ? LuaNumber.Format( value.Number ) : value.String is null ? LuaValue.Nil : value );
		AddGetter( "GetVector", value => VectorApi.Make( api, ReadVector( value ) ) );
		AddGetter( "GetVectorLinear", value => VectorApi.Make( api, ReadVector( value ) ) );
		AddGetter( "GetMatrix", value => value.Reference is LuaMatrix ? value : LuaValue.Nil );

		AddSetter( "SetFloat", call => call.Number( 3 ) );
		AddSetter( "SetInt", call => call.Integer( 3 ) );
		AddSetter( "SetString", call => call.String( 3 ) );
		AddSetter( "SetTexture", call => call[3].Reference is LuaTexture ? call[3] : FindTexture( call.String( 3 ) ) );
		AddSetter( "SetVector", call => VectorApi.Make( api, call.Vector( 3 ) ) );
		AddSetter( "SetVector4D", call => $"[{LuaNumber.Format( call.Number( 3 ) )} {LuaNumber.Format( call.Number( 4 ) )} {LuaNumber.Format( call.Number( 5 ) )} {LuaNumber.Format( call.Number( 6 ) )}]" );
		AddSetter( "SetMatrix", call => call.Matrix( 3 ) );
		AddSetter( "SetUndefined", _ => default );
		api.Add( "IMaterial:GetVector4D", call =>
		{
			var numbers = ReadNumbers( call.Object<LuaMaterial>( 1, "IMaterial" ).Values.GetValueOrDefault( call.String( 2 ).ToLowerInvariant() ).String?.Text ?? "" );
			return numbers.Length < 4 ? call.Return() : call.Return( [numbers[0], numbers[1], numbers[2], numbers[3]] );
		} );
		api.Add( "IMaterial:GetColor", call =>
		{
			var texture = call.Object<LuaMaterial>( 1, "IMaterial" ).Texture ?? missing;
			return call.Return( ReadPixel( texture, call.Integer( 2 ), call.Integer( 3 ) ) );
		} );
		api.Add( "IMaterial:SetShader", call =>
		{
			call.Object<LuaMaterial>( 1, "IMaterial" ).Shader = call.String( 2 );
			return call.Return();
		} );
	}

	private void AddTextureClass( LuaApi api )
	{
		void Get( string name, Func<LuaTexture, LuaValue> get )
		{
			api.Add( $"ITexture:{name}", call => call.Return( get( call.Object<LuaTexture>( 1, "ITexture" ) ) ) );
		}

		Get( "GetName", texture => texture.Name );
		api.Add( "ITexture:GetColor", call => call.Return( ReadPixel( call.Object<LuaTexture>( 1, "ITexture" ), call.Integer( 2 ), call.Integer( 3 ) ) ) );
		Get( "Width", texture => texture.Width );
		Get( "Height", texture => texture.Height );
		Get( "GetMappingWidth", texture => texture.Width );
		Get( "GetMappingHeight", texture => texture.Height );
		Get( "IsError", texture => texture.IsMissing );
		Get( "IsErrorTexture", texture => texture.IsMissing );
		Get( "GetNumAnimationFrames", _ => 1 );
		Get( "Download", _ => default );
		Get( "__tostring", texture => $"Texture [{texture.Name}]" );
	}

	private LuaValue ReadPixel( LuaTexture texture, int x, int y )
	{
		var colour = x >= 0 && y >= 0 && x < texture.Width && y < texture.Height ? lua.Screen.GetPixel( texture, x, y ) : default;
		return GlobalApi.MakeColour( lua, (colour.Red, colour.Green, colour.Blue, colour.Alpha) );
	}

	// returns the numbers of a setting, which a file may write as [1 1 1] or {255 255 255}
	public static Vector ReadVector( LuaValue value )
	{
		if ( value.Reference is LuaVector vector )
			return vector.Value;

		var text = value.IsNumber ? LuaNumber.Format( value.Number ) : value.String?.Text ?? "";
		var numbers = ReadNumbers( text );
		var scale = text.TrimStart().StartsWith( '{' ) ? 1 / 255f : 1;
		return numbers.Length switch
		{
			0 => Vector.Zero,
			< 3 => new Vector( numbers[0] * scale ),
			_ => new Vector( numbers[0], numbers[1], numbers[2] ) * scale
		};
	}

	private static float[] ReadNumbers( string text )
	{
		return text.Split( [' ', '\t', '[', ']', '{', '}'], StringSplitOptions.RemoveEmptyEntries ).Select( part => float.TryParse( part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) ? number : 0 ).ToArray();
	}
}
