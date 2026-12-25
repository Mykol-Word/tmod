// the engine's events, which reach scripts as hooks once one listens
public static class GameEventApi
{
	public static void Add( ClientLua lua )
	{
		lua.Api.Add( "gameevent.Listen", call =>
		{
			var name = LuaText.FromBytes( call.String( 1 ) );

			if ( !lua.Client.Events.Listen( name ) )
				lua.Api.ReportMissing( $"game event {name}" );

			return call.Return();
		} );
	}

	// runs the hook of an event that arrived
	public static void Tell( ClientLua lua, string name, IReadOnlyDictionary<string, object> values )
	{
		var table = new LuaTable();

		foreach ( var (key, value) in values )
		{
			table[key] = value switch
			{
				string text => LuaText.ToBytes( text ),
				double number => number,
				_ => value is true
			};
		}

		lua.RunHook( name, table );
	}
}
