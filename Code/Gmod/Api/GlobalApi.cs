using System;
using System.Text;

// gmod's functions without a library name that belong to nothing else, and running other scripts
public static class GlobalApi
{
	private const string DEFAULT_IDENTIFIER = "RunString";
	private const string MODULES = "includes/modules/";

	private static readonly DateTime START = DateTime.UtcNow;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var globals = lua.Runtime.Globals;
		globals["CLIENT"] = LuaValue.True;
		globals["SERVER"] = LuaValue.False;
		globals["CLIENT_DLL"] = LuaValue.True;
		globals["GAME_DLL"] = LuaValue.False;
		globals["MENU_DLL"] = LuaValue.False;
		globals["BRANCH"] = "unknown";
		globals["VERSIONSTR"] = lua.Client.GameVersion;
		globals["VERSION"] = ReadVersion( lua.Client.GameVersion );
		globals["GAMEMODE_NAME"] = lua.Client.Gamemode;

		api.Add( "Global.include", call => Include( lua, call ) );
		api.Add( "Global.require", call => Require( lua, call ) );
		api.Add( "Global.module", call => AddModule( call ) );
		api.Add( "package.seeall", SeeAll );
		globals["package"].Table["loaded"] = new LuaTable();
		api.Add( "Global.AddCSLuaFile", call => call.Return() );

		// only servers offer files, but shared scripts call these on both sides
		api.Add( "resource.AddFile", call => call.Return() );
		api.Add( "resource.AddSingleFile", call => call.Return() );

		api.Add( "Global.CompileString", call => CompileString( lua, call ) );
		api.Add( "Global.CompileFile", call => CompileFile( lua, call ) );
		api.Add( "Global.RunString", call => RunString( lua, call ) );
		api.Add( "Global.RunStringEx", call => RunString( lua, call ) );
		api.Add( "Global.ProtectedCall", call => call.Return( lua.TryCall( call.Any( 1 ), out _, call.From( 2 ) ) ) );
		api.Add( "Global.DeriveGamemode", call => DeriveGamemode( lua, call ) );

		api.Add( "Global.FindMetaTable", call => call.Return( api.FindClass( call.String( 1 ) ) ) );
		api.Add( "Global.RegisterMetaTable", call =>
		{
			api.Register( call.String( 1 ), call.Table( 2 ) );
			return call.Return();
		} );

		AddTypes( api );
		api.Add( "Global.Msg", call => Print( lua, call, 1, "" ) );
		api.Add( "Global.MsgN", call => Print( lua, call, 1, "\n" ) );
		api.Add( "Global.MsgC", call => Print( lua, call, 1, "" ) );
		api.Add( "Global.Error", call => throw new LuaException( Join( call, 1 ) ) );
		api.Add( "Global.ErrorNoHalt", call => Warn( lua, call, "" ) );
		api.Add( "Global.ErrorNoHaltWithStack", call => Warn( lua, call, $"\n{call.Thread.GetTraceback()}" ) );

		api.Add( "Global.CurTime", call => call.Return( lua.Time ) );
		api.Add( "Global.UnPredictedCurTime", call => call.Return( lua.Time ) );
		api.Add( "Global.RealTime", call => call.Return( lua.RealTime ) );
		api.Add( "Global.VGUIFrameTime", call => call.Return( lua.RealTime ) );
		api.Add( "Global.SysTime", call => call.Return( (DateTime.UtcNow - START).TotalSeconds ) );
		api.Add( "Global.FrameTime", call => call.Return( lua.FrameTime ) );
		api.Add( "Global.FrameNumber", call => call.Return( lua.FrameNumber ) );
		api.Add( "Global.GetHostName", call => call.Return( lua.Client.ServerName ?? "" ) );
		api.Add( "gmod.GetGamemode", call => call.Return( globals["GAMEMODE"] ) );
		api.Add( "Global.IsFirstTimePredicted", call => call.Return( !lua.IsRepeating ) );

		api.Add( "Global.MsgAll", call =>
		{
			lua.Print( string.Concat( Enumerable.Range( 1, call.Count ).Select( index => call.Runtime.ToText( call[index] ) ) ) );
			return call.Return();
		} );
		api.Add( "Global.ColorToHSV", call => ConvertColour( call, false ) );
		api.Add( "Global.ColorToHSL", call => ConvertColour( call, true ) );
		api.Add( "Global.HSVToColor", call => call.Return( MakeColour( lua, FromHue( call.Number( 1 ), call.Number( 2 ), call.Number( 3 ) ) ) ) );
		api.Add( "Global.HSLToColor", call =>
		{
			// the same hue in the other model
			var value = call.Number( 3 ) + call.Number( 2 ) * Math.Min( call.Number( 3 ), 1 - call.Number( 3 ) );
			return call.Return( MakeColour( lua, FromHue( call.Number( 1 ), value == 0 ? 0 : 2 * (1 - call.Number( 3 ) / value), value ) ) );
		} );
	}

	// adds what tells types apart, which gmod's newer scripts replace but servers with older ones rely on
	private static void AddTypes( LuaApi api )
	{
		void AddCheck( string name, Func<LuaValue, bool> check )
		{
			api.Add( $"Global.{name}", call => call.Return( check( call[1] ) ) );
		}

		api.Add( "Global.type", call => call.Return( GetTypeName( call.Any( 1 ) ) ) );
		api.Add( "Global.TypeID", call => call.Return( GetTypeId( call[1] ) ) );
		AddCheck( "isstring", value => value.Type == LuaType.String );
		AddCheck( "isnumber", value => value.Type == LuaType.Number );
		AddCheck( "isbool", value => value.Type == LuaType.Boolean );
		AddCheck( "istable", value => value.Type == LuaType.Table );
		AddCheck( "isfunction", value => value.Type == LuaType.Function );
		AddCheck( "isvector", value => GetTypeName( value ) == "Vector" );
		AddCheck( "isangle", value => GetTypeName( value ) == "Angle" );
		AddCheck( "ismatrix", value => GetTypeName( value ) == "VMatrix" );
		AddCheck( "ispanel", value => GetTypeName( value ) == "Panel" );
		AddCheck( "isentity", value => value.Reference is LuaEntity );
		AddCheck( "IsEntity", value => value.Reference is LuaEntity );
	}

	private static string GetTypeName( LuaValue value )
	{
		return value.Reference is LuaUserdata data ? data.Kind : value.TypeName;
	}

	// returns the number gmod's TYPE_ constants give a type
	private static double GetTypeId( LuaValue value )
	{
		return value.Reference is LuaUserdata { Meta: { } meta } && meta["MetaID"].TryNumber( out var id ) ? id : (int)value.Type;
	}

	// returns a table with the methods gmod's lua gives colours
	public static LuaValue MakeColour( ClientLua lua, (double Red, double Green, double Blue, double Alpha) colour )
	{
		return new LuaTable { ["r"] = colour.Red, ["g"] = colour.Green, ["b"] = colour.Blue, ["a"] = colour.Alpha, Meta = lua.Api.FindClass( "Color" ) };
	}

	private static int Include( ClientLua lua, LuaCall call )
	{
		var path = call.String( 1 );
		var prototypes = call.Thread.Frames.ToArray().Reverse().Select( frame => frame.Prototype ).OfType<LuaPrototype>();

		// the file being run comes before the one a function that includes for others is from
		foreach ( var prototype in prototypes.OrderByDescending( prototype => prototype.IsFile ) )
		{
			if ( lua.Scripts.Find( path, prototype.File ) is { } file )
				return RunFile( lua, call, file );
		}

		if ( lua.Scripts.Find( path ) is { } absolute )
			return RunFile( lua, call, absolute );

		lua.Warn( $"couldn't include file '{path}' - file not found" );
		return call.Return();
	}

	private static int Require( ClientLua lua, LuaCall call )
	{
		var name = call.String( 1 );

		if ( lua.Scripts.Find( $"{MODULES}{name}.lua" ) is { } file )
		{
			var loaded = lua.Runtime.Globals["package"].Table["loaded"].Table;

			if ( !loaded[name].IsNil )
				return call.Return();

			loaded[name] = LuaValue.True;
			return RunFile( lua, call, file );
		}

		throw new LuaException( $"module '{name}' is not in lua, and binary modules cannot run here" );
	}

	// runs a file, reporting mistakes in its source without stopping whoever wanted it
	private static int RunFile( ClientLua lua, LuaCall call, string file )
	{
		LuaClosure script;

		try
		{
			script = lua.Load( file );
		}
		catch ( LuaSyntaxException error )
		{
			lua.Report( error );
			return call.Return();
		}

		return call.Return( call.Thread.CallAll( script ).ToArray() );
	}

	// gives the running file a table of its own for globals, which is also a global of that name
	private static int AddModule( LuaCall call )
	{
		var name = call.String( 1 );
		var globals = call.Runtime.Globals;
		var module = globals;

		// one may be inside of another, as in math.ease
		foreach ( var part in name.Split( '.' ) )
		{
			if ( module[part].Table is not { } inner )
				module[part] = inner = module[part].IsNil ? new LuaTable() : throw new LuaException( $"name conflict for module '{name}'" );

			module = inner;
		}

		module["_M"] = module;
		module["_NAME"] = name;
		module["_PACKAGE"] = name.Contains( '.' ) ? name[..(name.LastIndexOf( '.' ) + 1)] : "";
		globals["package"].Table["loaded"].Table[name] = module;
		call.Thread.Frames[^1].Closure.Environment = module;

		for ( var i = 2; i <= call.Count; i++ )
		{
			call.Runtime.Call( call[i], module );
		}

		return call.Return();
	}

	// returns a version like 2026.04.29 as the number scripts compare, 260429
	private static int ReadVersion( string version )
	{
		var digits = version.Replace( ".", "" );
		return digits.Length > 2 && int.TryParse( digits[2..], out var number ) ? number : 0;
	}

	private static int SeeAll( LuaCall call )
	{
		var module = call.Table( 1 );
		module.Meta ??= new LuaTable();
		module.Meta["__index"] = call.Runtime.Globals;
		return call.Return();
	}

	private static LuaClosure Compile( LuaCall call, string identifier )
	{
		return call.Runtime.Load( Encoding.Latin1.GetBytes( call.String( 1 ) ), identifier );
	}

	private static int CompileString( ClientLua lua, LuaCall call )
	{
		try
		{
			return call.Return( Compile( call, call.String( 2 ) ) );
		}
		catch ( LuaSyntaxException error )
		{
			return Refuse( lua, call, error );
		}
	}

	private static int RunString( ClientLua lua, LuaCall call )
	{
		LuaClosure script;

		try
		{
			script = Compile( call, call.String( 2, DEFAULT_IDENTIFIER ) );
		}
		catch ( LuaSyntaxException error )
		{
			return Refuse( lua, call, error );
		}

		lua.TryCall( script, out _ );
		return call.Return();
	}

	// gives a syntax error to lua if its third argument asked for that, or reports it
	private static int Refuse( ClientLua lua, LuaCall call, LuaSyntaxException error )
	{
		if ( call.Count >= 3 && !call[3].IsTrue )
			return call.Return( error.Message );

		lua.Report( error );
		return call.Return();
	}

	private static int CompileFile( ClientLua lua, LuaCall call )
	{
		if ( lua.Scripts.Find( call.String( 1 ) ) is not { } file )
			return call.Return();

		try
		{
			return call.Return( lua.Load( file ) );
		}
		catch ( LuaSyntaxException error )
		{
			lua.Report( error );
			return call.Return();
		}
	}

	private static int DeriveGamemode( ClientLua lua, LuaCall call )
	{
		var name = call.String( 1 );

		if ( lua.Runtime.Globals["GM"].Table is { } gamemode )
			gamemode["DerivedFrom"] = name;

		lua.LoadGamemode( name );
		return call.Return();
	}

	private static string Join( LuaCall call, int first )
	{
		var text = new StringBuilder();

		for ( var i = first; i <= call.Count; i++ )
		{
			// colours only change how the text after them looks
			if ( call.Function.Name != "MsgC" || call[i].Table is null )
				text.Append( call.Runtime.ToText( call[i] ) );
		}

		return text.ToString();
	}

	private static int Print( ClientLua lua, LuaCall call, int first, string end )
	{
		lua.Print( Join( call, first ) + end );
		return call.Return();
	}

	private static int Warn( ClientLua lua, LuaCall call, string traceback )
	{
		lua.Warn( $"[ERROR] {call.Thread.GetPlace( 1 )}{Join( call, 1 ).TrimEnd()}{traceback}" );
		return call.Return();
	}

	private static int ConvertColour( LuaCall call, bool is_lightness )
	{
		var table = call.Table( 1 );
		table["r"].TryNumber( out var red );
		table["g"].TryNumber( out var green );
		table["b"].TryNumber( out var blue );
		(red, green, blue) = (red / 255, green / 255, blue / 255);

		var high = Math.Max( red, Math.Max( green, blue ) );
		var low = Math.Min( red, Math.Min( green, blue ) );
		var range = high - low;
		var hue = range == 0 ? 0 : high == red ? (green - blue) / range : high == green ? 2 + (blue - red) / range : 4 + (red - green) / range;
		hue = (hue * 60 + 360) % 360;

		if ( !is_lightness )
			return call.Return( (float)hue, (float)(high == 0 ? 0 : range / high), (float)high );

		var middle = (high + low) / 2;
		return call.Return( (float)hue, (float)(range == 0 ? 0 : range / (1 - Math.Abs( 2 * middle - 1 ))), (float)middle );
	}

	// returns the colour of a hue in degrees, with its saturation and value from 0 to 1
	private static (double, double, double, double) FromHue( double hue, double saturation, double value )
	{
		double Get( double offset )
		{
			var place = (offset + (hue % 360 + 360) % 360 / 60) % 6;
			return Math.Truncate( 255 * (value - value * saturation * Math.Clamp( Math.Min( place, 4 - place ), 0, 1 )) );
		}

		return (Get( 5 ), Get( 3 ), Get( 1 ), 255);
	}
}
