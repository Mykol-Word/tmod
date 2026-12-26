using Vector = System.Numerics.Vector3;

// lets lua's material proxies change materials to suit the entity they are drawn on
public sealed class MaterialProxies
{
	private static readonly string[] COLOURS = ["$color2", "$color"];
	private static readonly string[] GLOWS = ["$selfillumtint"];

	private readonly ClientLua lua;
	private readonly Dictionary<LuaMaterial, List<string>> started = new();

	public MaterialProxies( ClientLua lua )
	{
		this.lua = lua;
	}

	// lets a material's proxies change its settings for the entity it is drawn on
	public void Run( LuaMaterial material, LuaEntity entity )
	{
		if ( !started.TryGetValue( material, out var names ) )
			started[material] = names = Start( material );

		foreach ( var name in names )
		{
			lua.CallLibrary( "matproxy", "Call", name, material, entity );
		}
	}

	// returns the colour a material has on an entity and the one it glows with
	public (Vector Tint, Vector Glow) GetColours( LuaMaterial material, LuaEntity entity )
	{
		Run( material, entity );
		return (ReadColour( material, COLOURS ), ReadColour( material, GLOWS ));
	}

	private static Vector ReadColour( LuaMaterial material, string[] settings )
	{
		var colour = settings.Select( name => material.Values.GetValueOrDefault( name ) ).FirstOrDefault( value => !value.IsNil );
		return colour.IsNil ? Vector.One : MaterialApi.ReadVector( colour );
	}

	// returns true if one of a material's proxies chooses its colour
	public static bool HasColour( VmtFile file )
	{
		return Changes( file, COLOURS );
	}

	// returns true if one of a material's proxies chooses what it glows with
	public static bool HasGlow( VmtFile file )
	{
		return Changes( file, GLOWS );
	}

	private static bool Changes( VmtFile file, string[] settings )
	{
		return file.Proxies.Any( proxy => settings.Contains( proxy.Get( "resultvar" ).ToLowerInvariant() ) );
	}

	// starts the proxies of a material that lua has, returning the names to call them by
	private List<string> Start( LuaMaterial material )
	{
		var names = new List<string>();

		foreach ( var proxy in material.Proxies )
		{
			if ( !lua.CallLibrary( "matproxy", "ShouldOverrideProxy", proxy.Name ).IsTrue )
				continue;

			var values = new LuaTable();

			foreach ( var setting in proxy.Children.Where( child => child.Value is not null ) )
			{
				values[setting.Name.ToLowerInvariant()] = setting.Value;
			}

			var name = $"{material.Name}/{names.Count}/{proxy.Name}";
			lua.CallLibrary( "matproxy", "Init", proxy.Name, name, material, values );
			names.Add( name );
		}

		return names;
	}
}
