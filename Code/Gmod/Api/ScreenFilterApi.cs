using System;
using Vector = System.Numerics.Vector3;

// gmod's materials that change what is already on the screen instead of showing an image
public static class ScreenFilterApi
{
	// what only works through the functions gmod has for it
	private const string PASSES = "$passes";
	private const string BLURS = "$blurs";
	private const string RECOLOURS = "$recolours";
	private const string PREFIX = "$pp_colour_";

	// returns what a material does to the screen, or null if it is an image like others
	public static CanvasFilter? Read( ClientLua lua, LuaMaterial material )
	{
		float Get( string name, float standard )
		{
			return material.Values.GetValueOrDefault( name ).TryNumber( out var number ) && double.IsFinite( number ) ? (float)number : standard;
		}

		Vector GetColour( string name )
		{
			return new Vector( Get( $"{PREFIX}{name}r", 0 ), Get( $"{PREFIX}{name}g", 0 ), Get( $"{PREFIX}{name}b", 0 ) );
		}

		if ( material.Values.ContainsKey( PASSES ) )
		{
			lua.Api.ReportMissing( $"drawing with {material.Name}" );
			return new CanvasFilter();
		}

		if ( material.Values.ContainsKey( BLURS ) )
			return new CanvasFilter { Blur = MathF.Max( Get( "$blur", 1 ), 0 ) };

		if ( !material.Values.ContainsKey( RECOLOURS ) )
			return null;

		return new CanvasFilter
		{
			Brightness = MathF.Max( Get( $"{PREFIX}contrast", 1 ), 0 ),
			Saturation = MathF.Max( Get( $"{PREFIX}colour", 1 ), 0 ),
			Tint = Vector.Max( GetColour( "mul" ) + Vector.One, Vector.Zero ),
			Light = GetColour( "add" ) + new Vector( Get( $"{PREFIX}brightness", 0 ) )
		};
	}
}
