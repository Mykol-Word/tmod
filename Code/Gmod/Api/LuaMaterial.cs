using System;
using Vector = System.Numerics.Vector3;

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

	// the path that was asked for, if there is no such image
	public string Wanted { get; init; } = "";

	// what the game shows this with, made when it is first needed
	public object Shown { get; set; }

	public override string Kind => "ITexture";
}

// how a surface looks: an image and the settings it is drawn with
public sealed class LuaMaterial : LuaUserdata
{
	public const string SPRITE_MODE = "$spriterendermode";

	public string Name { get; init; } = "";
	public string Shader { get; set; } = "UnlitGeneric";
	public bool IsMissing { get; init; }

	// settings by their lowercase name, like $basetexture
	public Dictionary<string, LuaValue> Values { get; } = new();

	// what changes the settings for each entity the material is drawn on
	public IReadOnlyList<KeyValues> Proxies { get; init; } = [];
	public LuaTexture Texture => Values.GetValueOrDefault( "$basetexture" ).Reference as LuaTexture;
	public bool IsAdditive => Is( "$additive" ) || IsSprite && GetNumber( SPRITE_MODE, 0 ) is 3 or 5 or 9;

	// true if lua chose its image instead of its file
	public bool IsRepainted { get; set; }

	// true if whatever shows it says how it is drawn, by the render mode in one of its settings
	public bool IsSprite => Shader.Equals( "sprite", StringComparison.OrdinalIgnoreCase );

	public bool IsParticle => Shader.Equals( "spritecard", StringComparison.OrdinalIgnoreCase );

	// true if it bends the light behind it instead of having an image
	public bool IsLens => Shader.Equals( "refract", StringComparison.OrdinalIgnoreCase );

	// what the material itself multiplies its image by
	public Paint Colour
	{
		get
		{
			var colour = Vector.Clamp( MaterialApi.ReadVector( Values.GetValueOrDefault( "$color", 1 ) ), Vector.Zero, Vector.One ) * byte.MaxValue;
			var alpha = Values.GetValueOrDefault( "$alpha" ).TryNumber( out var number ) ? Math.Clamp( number, 0, 1 ) : 1;
			return new Paint( (byte)colour.X, (byte)colour.Y, (byte)colour.Z, (byte)(alpha * byte.MaxValue) );
		}
	}

	// true if this shows through what is in front of it
	public bool IgnoresDepth => Is( "$ignorez" ) || IsSprite && GetNumber( SPRITE_MODE, 0 ) is 3 or 9;

	// what the game shows this with on models, made when it is first needed
	public object Shown { get; set; }

	public override string Kind => "IMaterial";

	// returns a setting that is a number
	public float GetNumber( string name, float standard )
	{
		return Values.GetValueOrDefault( name ).TryNumber( out var number ) && double.IsFinite( number ) ? (float)number : standard;
	}

	// returns true for settings that are on
	public bool Is( string name )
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
