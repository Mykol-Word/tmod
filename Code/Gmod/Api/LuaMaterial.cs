// an image lua draws with, which may also be one it draws on
public sealed class LuaTexture : LuaUserdata
{
	public string Name { get; init; } = "";
	public int Width { get; init; }
	public int Height { get; init; }

	// true if lua draws on it, so that there is no file
	public bool IsTarget { get; init; }

	// true if there is no such image
	public bool IsMissing { get; init; }

	// what the game shows this with, made when it is first needed
	public object Shown { get; set; }

	public override string Kind => "ITexture";
}

// how a surface looks: an image and the settings it is drawn with
public sealed class LuaMaterial : LuaUserdata
{
	public string Name { get; init; } = "";
	public string Shader { get; set; } = "UnlitGeneric";
	public bool IsMissing { get; init; }

	// settings by their lowercase name, like $basetexture
	public Dictionary<string, LuaValue> Values { get; } = new();
	public LuaTexture Texture => Values.GetValueOrDefault( "$basetexture" ).Reference as LuaTexture;
	public bool IsAdditive => Is( "$additive" );

	// true if this shows through what is in front of it
	public bool IgnoresDepth => Is( "$ignorez" );

	// what the game shows this with on models, made when it is first needed
	public object Shown { get; set; }

	public override string Kind => "IMaterial";

	private bool Is( string name )
	{
		return Values.GetValueOrDefault( name ).TryNumber( out var number ) && number != 0;
	}
}

// how text looks
public sealed record LuaFont( string Face, float Size, int Weight )
{
	public bool IsItalic { get; init; }
	public bool IsUnderlined { get; init; }
	public bool IsStruck { get; init; }
	public bool HasShadow { get; init; }
	public bool HasOutline { get; init; }
	public float Blur { get; init; }
	public bool IsAdditive { get; init; }
}
