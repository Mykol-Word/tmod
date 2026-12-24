using System;
using System.Globalization;
using System.IO;
using Vector = System.Numerics.Vector3;

// one entity placed in a map, as the text keys its author gave it
public sealed class BspEntity
{
	private readonly Dictionary<string, string> keys = new( StringComparer.OrdinalIgnoreCase );

	public string ClassName => Get( "classname" );
	public Vector Origin => GetVector( "origin" );
	public Vector Angles => GetVector( "angles" );

	// returns every entity in a map's entity text, throwing if it is malformed
	public static List<BspEntity> ParseAll( string text )
	{
		var entities = new List<BspEntity>();
		BspEntity current = null;
		string key = null;

		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] == '{' )
			{
				current = new BspEntity();
				entities.Add( current );
			}
			else if ( text[i] == '"' )
			{
				var end = text.IndexOf( '"', i + 1 );

				if ( end < 0 || current is null )
					throw new InvalidDataException( "malformed map entities" );

				var token = text.Substring( i + 1, end - i - 1 );
				i = end;

				if ( key is null )
				{
					key = token;
					continue;
				}

				current.keys.TryAdd( key, token );
				key = null;
			}
		}

		return entities;
	}

	// returns a key's text, empty if it is not set
	public string Get( string key )
	{
		return keys.GetValueOrDefault( key, "" );
	}

	// returns the numbers in a key's text, stopping at the first that is not one
	public float[] GetNumbers( string key )
	{
		var numbers = new List<float>();

		foreach ( var part in Get( key ).Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
		{
			if ( !float.TryParse( part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) || !float.IsFinite( number ) )
				break;

			numbers.Add( number );
		}

		return numbers.ToArray();
	}

	// returns a key holding three numbers, zero if it does not
	public Vector GetVector( string key )
	{
		var numbers = GetNumbers( key );
		return numbers.Length >= 3 ? new Vector( numbers[0], numbers[1], numbers[2] ) : Vector.Zero;
	}
}
