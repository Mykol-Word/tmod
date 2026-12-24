using Vector = System.Numerics.Vector3;

// something in the world as lua holds it, which is NULL once it is gone
public sealed class LuaEntity : LuaUserdata
{
	// the number of things only this client has
	public const int CLIENT_ONLY = -1;

	// what the server says about it, or null for things only this client has and NULL
	public Entity Source { get; init; }
	public int Index { get; init; }
	public string ClassName { get; init; } = "";
	public bool IsValid { get; set; }

	// what lua keeps on it
	public LuaTable Table { get; set; } = new();

	// what lua changed on this side only, over what the server says
	public Vector? Position { get; set; }
	public Vector? Angles { get; set; }
	public string Model { get; set; }
	public string Material { get; set; }
	public bool IsHidden { get; set; }
	public LuaEntity Parent { get; set; }
	public Dictionary<string, double> Numbers { get; } = new();
	public Dictionary<string, LuaValue> Variables { get; } = new();
	public Dictionary<string, LuaValue> Proxies { get; } = new();
	public Dictionary<int, string> SubMaterials { get; } = new();
	public Dictionary<int, int> BodyGroups { get; } = new();
	public uint? Colour { get; set; }

	public override string Kind => Meta?["MetaName"].String?.Text ?? "Entity";
}
