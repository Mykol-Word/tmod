using System;
using System.Globalization;
using Vector = System.Numerics.Vector3;

// where on a texture each place of a surface is: each axis takes a share of both of the surface's, and starts somewhere
public readonly record struct TextureTransform( Vector U, Vector V )
{
	public static readonly TextureTransform Identity = new( Vector.UnitX, Vector.UnitY );

	// returns what a material's text like "center .5 .5 scale 2 2 rotate 45 translate 0 0" means
	public static TextureTransform Parse( string text )
	{
		var words = text.Split( [' ', '\t', '[', ']'], StringSplitOptions.RemoveEmptyEntries );

		float Read( string name, int index, float standard )
		{
			var place = Array.FindIndex( words, word => word.Equals( name, StringComparison.OrdinalIgnoreCase ) );
			return place >= 0 && place + 1 + index < words.Length && float.TryParse( words[place + 1 + index], NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) && float.IsFinite( number ) ? number : standard;
		}

		var (sin, cos) = MathF.SinCos( Read( "rotate", 0, 0 ) * MathF.PI / 180 );
		var (center_u, center_v) = (Read( "center", 0, 0 ), Read( "center", 1, 0 ));
		var (scale_u, scale_v) = (Read( "scale", 0, 1 ), Read( "scale", 1, 1 ));
		var u = new Vector( cos * scale_u, -sin * scale_v, 0 );
		var v = new Vector( sin * scale_u, cos * scale_v, 0 );
		u.Z = center_u - u.X * center_u - u.Y * center_v + Read( "translate", 0, 0 );
		v.Z = center_v - v.X * center_u - v.Y * center_v + Read( "translate", 1, 0 );
		return new TextureTransform( u, v );
	}

	// returns the same for a texture that repeats a number of times as often
	public TextureTransform Scale( float across, float down )
	{
		return new TextureTransform( U * across, V * down );
	}
}
