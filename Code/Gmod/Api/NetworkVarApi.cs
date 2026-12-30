using System;
using Vector = System.Numerics.Vector3;

// the three ways gmod's lua networks variables of entities, and the first two for the whole server
public static class NetworkVarApi
{
	private const string NUMBERED_TABLE = "m_GMOD_DataTable";
	private const int STRING_COUNT = 4;
	private const int SLOT_COUNT = 32;
	private const int MOST_NAMES = 4096;

	private static (string Name, LuaValue Default)[] TYPES =>
	[
		("Bool", LuaValue.False), ("Int", 0), ("Float", 0), ("String", ""), ("Entity", default), ("Vector", default), ("Angle", default), ("Var", default)
	];

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var names = new Dictionary<LuaString, SharedName>();

		foreach ( var (type, standard) in TYPES )
		{
			AddOld( lua, type, standard, "NW", "Global" );
			AddOld( lua, type, standard, "Networked", null );
			AddNew( lua, names, type, standard, "NW2", "Global2" );
			AddNew( lua, names, type, standard, "Networked2", null );

			if ( type != "Var" )
				AddNumbered( lua, type, standard );
		}

		api.GetClass( "Entity" )["SetNetworkedNumber"] = api.GetClass( "Entity" )["SetNetworkedFloat"];
		api.Add( "Entity:SetNWVarProxy", call => SetProxy( call ) );
		api.Add( "Entity:SetNetworkedVarProxy", call => SetProxy( call ) );
		api.Add( "Entity:SetNW2VarProxy", call => SetProxy( call ) );
		api.Add( "Entity:GetNWVarProxy", call => call.Return( call.Entity( 1 ).Proxies.GetValueOrDefault( call.String( 2 ) ) ) );
		api.Add( "Entity:GetNWVarTable", call => call.Return( ToTable( lua, lua.Client.NetworkVars.GetAll( GetHandle( call.Entity( 1 ) ) ), "" ) ) );
		api.Add( "Entity:GetNW2VarTable", call => call.Return( ToTable( lua, call.Entity( 1 ) ) ) );
		api.Add( "Global.BuildNetworkedVarsTable", call => call.Return( new LuaTable() ) );
	}

	// tells a script that watches one of an entity's named values that it changed
	public static void TellChange( ClientLua lua, LuaEntity entity, string name, object old, object value )
	{
		var type = value is Vector ? "Vector" : "";

		if ( entity.IsValid && entity.Proxies.TryGetValue( name, out var proxy ) )
			lua.Call( proxy, entity, name, ToLua( lua, old, type ), ToLua( lua, value, type ) );
	}

	// tells scripts which of the values kept on an entity changed since the last time
	public static void TellChanges( ClientLua lua, LuaEntity entity )
	{
		if ( entity.Source?.Get( NUMBERED_TABLE ).Object is not Dictionary<int, GmodValue> values || values == entity.SeenValues )
			return;

		var seen = entity.SeenValues;
		entity.SeenValues = values;

		foreach ( var (id, value) in values )
		{
			var old = seen is not null && seen.TryGetValue( id, out var before ) ? before : default;

			if ( old != value )
				lua.RunHook( "EntityNetworkedVarChanged", entity, lua.Client.GetVariableName( id ), old.Type == GmodValueType.None ? LuaValue.Nil : ToLua( lua, old ), ToLua( lua, value ) );
		}
	}

	// adds the kind that is sent as a message once and kept by name
	private static void AddOld( ClientLua lua, string type, LuaValue standard, string prefix, string global_prefix )
	{
		LuaValue Get( LuaCall call, LuaEntity entity, int first )
		{
			var name = call.String( first );
			var value = entity.Variables.TryGetValue( name, out var changed ) ? changed : ToLua( lua, lua.Client.NetworkVars.Get<object>( GetHandle( entity ), name ), type );
			return value.IsNil ? GetFallback( lua, call, first + 1, type, standard ) : value;
		}

		lua.Api.Add( $"Entity:Get{prefix}{type}", call => call.Return( Get( call, call.Entity( 1 ), 2 ) ) );
		lua.Api.Add( $"Entity:Set{prefix}{type}", call => Set( call, call.Entity( 1 ), "", 2 ) );

		if ( global_prefix is null )
			return;

		lua.Api.Add( $"Global.Get{global_prefix}{type}", call =>
		{
			var value = lua.Globals.Variables.TryGetValue( call.String( 1 ), out var changed ) ? changed : ToLua( lua, lua.Client.NetworkVars.Get<object>( NetworkVars.GLOBAL, call.String( 1 ) ), type );
			return call.Return( value.IsNil ? GetFallback( lua, call, 2, type, standard ) : value );
		} );
		lua.Api.Add( $"Global.Set{global_prefix}{type}", call => Set( call, lua.Globals, "", 1 ) );
	}

	// adds the kind that is part of the entity and kept by the number of its name
	private static void AddNew( ClientLua lua, Dictionary<LuaString, SharedName> names, string type, LuaValue standard, string prefix, string global_prefix )
	{
		LuaValue Get( LuaCall call, LuaEntity entity, int first )
		{
			var text = call[first].String ?? new LuaString( call.String( first ) );

			if ( !names.TryGetValue( text, out var name ) )
			{
				// scripts may ask for names they never use again
				if ( names.Count == MOST_NAMES )
					names.Clear();

				names[text] = name = new SharedName( text.Text );
			}

			var value = entity.Variables.Count > 0 && entity.Variables.TryGetValue( name.Marked, out var changed ) ? changed : FindNew( lua, entity.Source, name );
			return value.IsNil ? GetFallback( lua, call, first + 1, type, standard ) : value;
		}

		lua.Api.Add( $"Entity:Get{prefix}{type}", call => call.Return( Get( call, call.Entity( 1 ), 2 ) ) );
		lua.Api.Add( $"Entity:Set{prefix}{type}", call => Set( call, call.Entity( 1 ), "2", 2 ) );

		if ( global_prefix is null )
			return;

		lua.Api.Add( $"Global.Get{global_prefix}{type}", call => call.Return( Get( call, lua.Entities.FindIndex( 0 ), 1 ) ) );
		lua.Api.Add( $"Global.Set{global_prefix}{type}", call => Set( call, lua.Entities.FindIndex( 0 ), "2", 1 ) );
	}

	// adds the kind scripted entities define up front, kept by number
	private static void AddNumbered( ClientLua lua, string type, LuaValue standard )
	{
		var property = type switch
		{
			"Bool" => "m_GMOD_bool",
			"Int" => "m_GMOD_int",
			"Float" => "m_GMOD_float",
			"Vector" => "m_GMOD_Vector",
			"Angle" => "m_GMOD_QAngle",
			"Entity" => "m_GMOD_EHANDLE",
			_ => "m_GMOD_String"
		};
		var slots = Enumerable.Range( 0, SLOT_COUNT ).Select( index => GetSlot( property, index ) ).ToArray();

		lua.Api.Add( $"Entity:GetDT{type}", call =>
		{
			var entity = call.Entity( 1 );
			var index = call.Integer( 2 );

			if ( type == "String" && index is < 0 or >= STRING_COUNT )
				throw call.Fail( 2, "slot out of range" );

			var slot = index >= 0 && index < slots.Length ? slots[index] : GetSlot( property, index );

			if ( entity.Variables.TryGetValue( slot, out var changed ) )
				return call.Return( changed );

			var value = entity.Source?.Get( slot ) ?? default;
			return call.Return( type switch
			{
				"Bool" => value.Int != 0,
				"Int" => value.Int,
				"Float" => value.Float,
				"Vector" => VectorApi.Make( lua.Api, value.Vector ),
				"Angle" => AngleApi.Make( lua.Api, value.Vector ),
				"Entity" => lua.Entities.FindHandle( value.Int ),
				_ => value.Text
			} );
		} );
		lua.Api.Add( $"Entity:SetDT{type}", call =>
		{
			call.Entity( 1 ).Set( GetSlot( property, call.Integer( 2 ) ), call[3], lua.Api.Command );
			return call.Return();
		} );
	}

	// returns the property one of the numbered variables is kept in
	private static string GetSlot( string property, int index )
	{
		return property.EndsWith( "String" ) ? $"{property}{index}" : $"{property}.{index:000}";
	}

	private static int Set( LuaCall call, LuaEntity entity, string mark, int first )
	{
		entity.Set( mark + call.String( first ), call[first + 1] );
		return call.Return();
	}

	private static int SetProxy( LuaCall call )
	{
		var entity = call.Entity( 1 );

		if ( call[3].Function is { } function )
			entity.Proxies[call.String( 2 )] = function;
		else
			entity.Proxies.Remove( call.String( 2 ) );

		return call.Return();
	}

	private static int GetHandle( LuaEntity entity )
	{
		return entity.Source?.GetHandle() ?? Entity.NO_HANDLE;
	}

	private static LuaValue GetFallback( ClientLua lua, LuaCall call, int index, string type, LuaValue standard )
	{
		if ( !call[index].IsNil )
			return call[index];

		return type switch
		{
			"Entity" => lua.Entities.Null,
			"Vector" => VectorApi.Make( lua.Api, default ),
			"Angle" => AngleApi.Make( lua.Api, default ),
			_ => standard
		};
	}

	// returns a value the server sent as lua holds it, or nil if there is none
	private static LuaValue ToLua( ClientLua lua, object value, string type )
	{
		return value switch
		{
			bool flag => flag,
			float number => number,
			int handle => lua.Entities.FindHandle( handle ),
			string text => LuaText.ToBytes( text ),
			Vector vector => type == "Angle" ? AngleApi.Make( lua.Api, vector ) : VectorApi.Make( lua.Api, vector ),
			_ => default
		};
	}

	private static LuaValue FindNew( ClientLua lua, Entity entity, SharedName name )
	{
		return entity?.Get( NUMBERED_TABLE ).Object is Dictionary<int, GmodValue> values && name.GetNumber( lua ) is >= 0 and var id && values.TryGetValue( id, out var value ) ? ToLua( lua, value ) : default;
	}

	private static LuaValue ToLua( ClientLua lua, GmodValue value )
	{
		return value.Type switch
		{
			GmodValueType.Float => value.Value.Float,
			GmodValueType.Int => value.Value.Int,
			GmodValueType.Bool => value.Value.Int != 0,
			GmodValueType.Vector => VectorApi.Make( lua.Api, value.Value.Vector ),
			GmodValueType.Angle => AngleApi.Make( lua.Api, value.Value.Vector ),
			GmodValueType.Entity => lua.Entities.FindHandle( value.Value.Int ),
			GmodValueType.String => LuaText.ToBytes( value.Value.Text ),
			_ => default
		};
	}

	private static LuaTable ToTable( ClientLua lua, IEnumerable<KeyValuePair<string, object>> values, string type )
	{
		var table = new LuaTable();

		foreach ( var (name, value) in values )
		{
			table[name] = ToLua( lua, value, type );
		}

		return table;
	}

	private static LuaTable ToTable( ClientLua lua, LuaEntity entity )
	{
		var table = new LuaTable();

		if ( entity.Source?.Get( NUMBERED_TABLE ).Object is not Dictionary<int, GmodValue> values )
			return table;

		foreach ( var (id, value) in values )
		{
			table[lua.Client.GetVariableName( id )] = ToLua( lua, value );
		}

		return table;
	}

	// a name scripts ask for again and again
	private sealed class SharedName( string text )
	{
		private int number = -1;
		private int asked = -1;

		// the name as what this side changed is kept by
		public string Marked { get; } = "2" + text;

		// returns the number the server gave the name, or -1 while it has none
		public int GetNumber( ClientLua lua )
		{
			if ( number >= 0 || asked == lua.FrameNumber )
				return number;

			asked = lua.FrameNumber;
			return number = lua.Client.FindVariable( text );
		}
	}
}
