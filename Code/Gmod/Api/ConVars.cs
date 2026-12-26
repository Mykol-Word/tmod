using System;
using System.Globalization;
using System.IO;

// a setting lua or the server made
public sealed class ConVar : LuaUserdata
{
	public string Name { get; init; }
	public string Default { get; init; }
	public string Help { get; init; } = "";
	public ConVarFlags Flags { get; init; }
	public double? Lowest { get; init; }
	public double? Highest { get; init; }
	public string Text { get; set; }

	public override string Kind => "ConVar";

	// the number the text starts with, or 0
	public double Number => LuaNumber.TryParse( Text.Trim(), out var number ) ? number : 0;
}

[Flags]
public enum ConVarFlags
{
	None = 0,
	Archive = 1 << 7,
	UserInfo = 1 << 9,
	LuaClient = 1 << 18,
	LuaServer = 1 << 19
}

// gmod's settings and console commands
public sealed class ConVars
{
	private const int ID = 27;
	private const string SAVED = "convars.txt";
	private const int MAX_TEXT = 255;
	private const int MAX_BASES = 8;

	// stands before the settings the server is told of and that are kept
	private const char SENT = '+';

	private readonly ClientLua lua;
	private readonly Dictionary<string, ConVar> all = new( StringComparer.OrdinalIgnoreCase );
	private readonly HashSet<string> commands = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, Action<string[]>> own_commands = new( StringComparer.OrdinalIgnoreCase );
	private Dictionary<string, string> saved;

	public ConVars( ClientLua lua )
	{
		this.lua = lua;
		var api = lua.Api;
		api.AddClass( "ConVar", ID );

		api.Add( "Global.CreateConVar", Create );
		api.Add( "Global.ConVarExists", call => call.Return( Find( call.String( 1 ) ) is not null ) );
		api.Add( "Global.GetConVar_Internal", call => call.Return( Find( call.String( 1 ) ) ) );
		api.Add( "Global.AddConsoleCommand", call =>
		{
			commands.Add( call.String( 1 ) );
			return call.Return();
		} );
		api.Add( "Global.IsConCommandBlocked", call => call.Return( LuaValue.False ) );
		api.Add( "Global.RunConsoleCommand", RunCommand );

		Add( "GetName", variable => variable.Name );
		Add( "GetString", variable => variable.Text );
		Add( "GetInt", variable => Math.Truncate( variable.Number ) );
		Add( "GetFloat", variable => (float)variable.Number );
		Add( "GetBool", variable => Math.Truncate( variable.Number ) != 0 );
		Add( "GetDefault", variable => variable.Default );
		Add( "GetHelpText", variable => variable.Help );
		Add( "GetFlags", variable => (int)variable.Flags );
		Add( "GetMin", variable => variable.Lowest is { } lowest ? lowest : LuaValue.Nil );
		Add( "GetMax", variable => variable.Highest is { } highest ? highest : LuaValue.Nil );
		Add( "__tostring", variable => $"ConVar [{variable.Name}]" );
		api.Add( "ConVar:IsFlagSet", call => call.Return( (Get( call ).Flags & (ConVarFlags)call.Integer( 2 )) != 0 ) );

		AddSetter( "SetString", call => call.String( 2 ) );
		AddSetter( "SetInt", call => LuaNumber.Format( Math.Truncate( call.Number( 2 ) ) ) );
		AddSetter( "SetFloat", call => call.Number( 2 ).ToString( "0.000000", CultureInfo.InvariantCulture ) );
		AddSetter( "SetBool", call => call[2].IsTrue ? "1" : "0" );
		AddSetter( "Revert", call => Get( call ).Default );
	}

	// adds the settings gmod itself has, from lines of a name and a value
	public void AddStandard( string text )
	{
		foreach ( var line in text.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.Split( ' ', 2 );
			var value = parts.Length > 1 ? parts[1] : "";
			var is_sent = parts[0][0] == SENT;
			Declare( new ConVar { Name = parts[0].TrimStart( SENT ), Default = value, Text = value, Flags = is_sent ? ConVarFlags.Archive | ConVarFlags.UserInfo : ConVarFlags.None, Meta = lua.Api.GetClass( "ConVar" ) } );
		}
	}

	// adds the settings a gamemode and those it is built on list in their files
	public void AddGamemode( string name )
	{
		for ( var left = MAX_BASES; left > 0 && name.Length > 0; left-- )
		{
			if ( lua.Files.Read( $"gamemodes/{name}/{name}.txt" ) is not { } contents )
				return;

			if ( ReadGamemode( name, contents ) is not { } about )
				return;

			foreach ( var setting in about.Settings.Where( setting => !all.ContainsKey( setting.Name ) ) )
			{
				Declare( new ConVar { Name = setting.Name, Default = setting.Default, Text = setting.Default, Help = setting.Help, Meta = lua.Api.GetClass( "ConVar" ) } );
			}

			name = about.Base == name ? "" : about.Base;
		}
	}

	private GamemodeFile ReadGamemode( string name, byte[] contents )
	{
		try
		{
			return new GamemodeFile( name, LuaText.Decode( contents ) );
		}
		catch ( InvalidDataException )
		{
			lua.Warn( $"the settings of the gamemode {name} could not be read" );
			return null;
		}
	}

	// makes a setting known, with what the player last chose if it is kept, and tells the server if it is for that
	private void Declare( ConVar variable )
	{
		all[variable.Name] = variable;

		if ( variable.Flags.HasFlag( ConVarFlags.Archive ) && LoadSaved().TryGetValue( variable.Name, out var text ) )
			variable.Text = text;

		if ( variable.Flags.HasFlag( ConVarFlags.UserInfo ) )
			lua.Client.SetUserInfo( variable.Name, variable.Text );
	}

	// makes a console command do something in the game
	public void AddCommand( string name, Action<string[]> action )
	{
		own_commands[name] = action;
	}

	// returns a setting, whose value the server decides if it sent one, or null if there is none
	public ConVar Find( string name )
	{
		var is_sent = lua.Client.ServerConVars.TryGetValue( name, out var text ) || lua.Client.UserInfo.TryGetValue( name, out text );

		if ( !all.TryGetValue( name, out var variable ) )
		{
			if ( !is_sent )
				return null;

			all[name] = variable = new ConVar { Name = name, Default = text, Meta = lua.Api.GetClass( "ConVar" ) };
		}

		if ( is_sent )
			variable.Text = text;

		return variable;
	}

	// changes a setting, saving it or telling the server if it was made for that
	public void Set( ConVar variable, string text )
	{
		var value = text.Length > MAX_TEXT ? text[..MAX_TEXT] : text;

		if ( (variable.Lowest is not null || variable.Highest is not null) && LuaNumber.TryParse( value.Trim(), out var number ) )
		{
			var clamped = Math.Clamp( number, variable.Lowest ?? double.MinValue, variable.Highest ?? double.MaxValue );
			value = clamped == number ? value : LuaNumber.Format( clamped );
		}
		else if ( variable.Lowest is { } lowest )
		{
			value = LuaNumber.Format( lowest );
		}

		var old = variable.Text;

		if ( old == value )
			return;

		variable.Text = value;

		if ( variable.Flags.HasFlag( ConVarFlags.UserInfo ) || lua.Client.UserInfo.ContainsKey( variable.Name ) )
			lua.Client.SetUserInfo( variable.Name, value );

		if ( variable.Flags.HasFlag( ConVarFlags.Archive ) )
			Save( variable );

		lua.CallLibrary( "cvars", "OnConVarChanged", variable.Name, old, value );
	}

	// runs a console command of lua's, the game's or the server's, or changes the setting of that name
	public void Run( string name, string[] arguments )
	{
		if ( own_commands.TryGetValue( name, out var action ) )
		{
			action( arguments );
			return;
		}

		if ( commands.Contains( name ) )
		{
			var list = new LuaTable();

			foreach ( var argument in arguments )
			{
				list.Add( argument );
			}

			lua.CallLibrary( "concommand", "Run", lua.LocalPlayer, name, list, string.Join( ' ', arguments ) );
			return;
		}

		if ( Find( name ) is { } variable )
		{
			if ( arguments.Length > 0 && !lua.Client.ServerConVars.ContainsKey( name ) )
				Set( variable, arguments[0] );

			return;
		}

		if ( lua.Client.State == SignonState.Full )
			lua.Client.SendCommand( string.Join( ' ', arguments.Select( Quote ).Prepend( name ) ) );
	}

	// runs a line the host of a server typed, where the server is asked first about what is not the game's own
	public void RunAsHost( string line )
	{
		foreach ( var command in Split( line ) )
		{
			var name = command[0];

			if ( own_commands.ContainsKey( name ) || commands.Contains( name ) || all.ContainsKey( name ) && !lua.Client.ServerConVars.ContainsKey( name ) )
				Run( name, command.Skip( 1 ).ToArray() );
			else
				lua.Client.SendCommand( string.Join( ' ', command.Select( Quote ).Prepend( "gmod_host" ) ) );
		}
	}

	// runs a line of commands as typed into the console
	public void Run( string line )
	{
		foreach ( var command in Split( line ) )
		{
			Run( command[0], command.Skip( 1 ).ToArray() );
		}
	}

	private static string Quote( string argument )
	{
		return argument.Length == 0 || argument.IndexOfAny( [' ', ';', '\t'] ) >= 0 ? $"\"{argument}\"" : argument;
	}

	// returns the words of each command, which semicolons outside quotes separate
	private static List<List<string>> Split( string line )
	{
		var commands = new List<List<string>>();
		var words = new List<string>();
		var word = "";
		var is_word = false;
		var is_quoted = false;

		void EndWord()
		{
			if ( is_word )
				words.Add( word );

			word = "";
			is_word = false;
		}

		foreach ( var letter in line + "\n" )
		{
			if ( letter == '"' )
			{
				if ( is_quoted )
					EndWord();

				is_quoted = !is_quoted;
				is_word = is_quoted;
			}
			else if ( !is_quoted && letter is ' ' or '\t' or ';' or '\n' )
			{
				EndWord();

				if ( letter is ';' or '\n' && words.Count > 0 )
				{
					commands.Add( words );
					words = new List<string>();
				}
			}
			else
			{
				word += letter;
				is_word = true;
			}
		}

		return commands;
	}

	private void Add( string name, Func<ConVar, LuaValue> get )
	{
		lua.Api.Add( $"ConVar:{name}", call => call.Return( get( Get( call ) ) ) );
	}

	private void AddSetter( string name, Func<LuaCall, string> read )
	{
		lua.Api.Add( $"ConVar:{name}", call =>
		{
			var variable = Get( call );

			if ( (variable.Flags & ConVarFlags.LuaClient) == 0 )
				throw new LuaException( $"cannot change {variable.Name}, which lua did not create" );

			Set( variable, read( call ) );
			return call.Return();
		} );
	}

	private static ConVar Get( LuaCall call )
	{
		return call.Object<ConVar>( 1, "ConVar" );
	}

	private int Create( LuaCall call )
	{
		var name = call.String( 1 );

		if ( Find( name ) is { } known )
			return call.Return( known );

		var flags = ReadFlags( call ) | ConVarFlags.LuaClient;
		var variable = new ConVar
		{
			Name = name,
			Default = call.String( 2 ),
			Flags = flags,
			Help = call.String( 4, "" ),
			Lowest = call[5].IsNil ? null : call.Number( 5 ),
			Highest = call[6].IsNil ? null : call.Number( 6 ),
			Text = call.String( 2 ),
			Meta = lua.Api.GetClass( "ConVar" )
		};
		Declare( variable );
		return call.Return( variable );
	}

	private static ConVarFlags ReadFlags( LuaCall call )
	{
		if ( call[3].Table is not { } list )
			return call[3].TryNumber( out var number ) ? (ConVarFlags)(int)number : ConVarFlags.None;

		var flags = ConVarFlags.None;

		foreach ( var flag in list.GetList() )
		{
			flags |= (ConVarFlags)(int)flag.Number;
		}

		return flags;
	}

	private int RunCommand( LuaCall call )
	{
		var arguments = new string[call.Count - 1];

		for ( var i = 0; i < arguments.Length; i++ )
		{
			arguments[i] = call.Runtime.ToText( call[i + 2] );
		}

		Run( call.String( 1 ), arguments );
		return call.Return();
	}

	private Dictionary<string, string> LoadSaved()
	{
		if ( saved is not null )
			return saved;

		saved = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );

		foreach ( var line in (lua.Settings.ReadText( SAVED ) ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var parts = line.TrimEnd( '\r' ).Split( ' ', 2 );
			saved[parts[0]] = parts.Length > 1 ? parts[1] : "";
		}

		return saved;
	}

	private void Save( ConVar variable )
	{
		LoadSaved()[variable.Name] = variable.Text.Replace( '\n', ' ' );
		lua.Settings.WriteText( SAVED, string.Join( '\n', saved.Select( pair => $"{pair.Key} {pair.Value}" ) ) );
	}
}
