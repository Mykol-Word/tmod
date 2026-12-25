using System;
using System.IO;
using Vector = System.Numerics.Vector3;

// a named object with values, as valve's tools save them
public sealed class DmxElement
{
	public string Type { get; init; } = "";
	public string Name { get; init; } = "";
	public Dictionary<string, object> Values { get; } = new( StringComparer.OrdinalIgnoreCase );

	public float GetFloat( string name, float standard = 0 )
	{
		return Values.GetValueOrDefault( name ) switch
		{
			float number when float.IsFinite( number ) => number,
			int number => number,
			bool flag => flag ? 1 : 0,
			_ => standard
		};
	}

	public int GetInt( string name, int standard = 0 )
	{
		return (int)Math.Clamp( GetFloat( name, standard ), -1e9f, 1e9f );
	}

	public bool GetBool( string name, bool standard = false )
	{
		return GetFloat( name, standard ? 1 : 0 ) != 0;
	}

	public string GetText( string name, string standard = "" )
	{
		return Values.GetValueOrDefault( name ) as string ?? standard;
	}

	public Vector GetVector( string name, Vector standard = default )
	{
		return Values.GetValueOrDefault( name ) is Vector vector && float.IsFinite( vector.LengthSquared() ) ? vector : standard;
	}

	// returns a colour with values from 0 to 1, or white if there is none
	public (Vector Colour, float Alpha) GetColour( string name )
	{
		return Values.GetValueOrDefault( name ) is Paint paint ? (new Vector( paint.Red, paint.Green, paint.Blue ) / byte.MaxValue, paint.Alpha / (float)byte.MaxValue) : (Vector.One, 1);
	}

	public DmxElement GetElement( string name )
	{
		return Values.GetValueOrDefault( name ) as DmxElement;
	}

	public IEnumerable<DmxElement> GetElements( string name )
	{
		return Values.GetValueOrDefault( name ) is List<object> list ? list.OfType<DmxElement>() : [];
	}
}

// a binary file of valve's data model exchange format, which particles are saved in
public sealed class DmxFile
{
	private const string ENCODING = "encoding binary ";
	private const int LONGEST_HEADER = 256;
	private const int MAX_ELEMENTS = 200000;
	private const int ID_SIZE = 16;
	private const int ARRAYS = 14;
	private const int OUTSIDE = -2;

	private readonly ByteView file;
	private readonly int version;
	private readonly string[] words = [];
	private int at;

	public List<DmxElement> Elements { get; } = new();

	// reads every element of a file, throwing if it is malformed
	public DmxFile( byte[] contents )
	{
		file = new ByteView( contents );
		var header = ReadText();
		var start = header.IndexOf( ENCODING, StringComparison.Ordinal );

		if ( start < 0 || header.Length > LONGEST_HEADER || !int.TryParse( header[(start + ENCODING.Length)..].Split( ' ' )[0], out version ) || version is < 1 or > 5 )
			throw new InvalidDataException( "not a binary dmx" );

		if ( version >= 2 )
			words = new string[version >= 4 ? ReadCount( 1 ) : ReadShort()];

		for ( var i = 0; i < words.Length; i++ )
		{
			words[i] = ReadText();
		}

		var count = ReadCount( ID_SIZE );

		if ( count > MAX_ELEMENTS )
			throw new InvalidDataException( $"{count} elements are too many" );

		for ( var i = 0; i < count; i++ )
		{
			Elements.Add( new DmxElement { Type = ReadWord(), Name = version >= 4 ? ReadWord() : ReadText() } );
			at += ID_SIZE;
		}

		foreach ( var element in Elements )
		{
			ReadValues( element );
		}
	}

	private void ReadValues( DmxElement element )
	{
		var count = ReadCount( 2 );

		for ( var i = 0; i < count; i++ )
		{
			var name = ReadWord();
			var type = (int)file.Byte( at++ );

			if ( type <= ARRAYS )
			{
				element.Values[name] = ReadValue( type, false );
				continue;
			}

			var list = new List<object>();
			var length = ReadCount( 1 );

			for ( var j = 0; j < length; j++ )
			{
				list.Add( ReadValue( type - ARRAYS, true ) );
			}

			element.Values[name] = list;
		}
	}

	private object ReadValue( int type, bool is_in_list )
	{
		switch ( type )
		{
			case 1:
				return ReadElement();
			case 2:
				return ReadInt();
			case 3:
				return ReadFloat();
			case 4:
				return file.Byte( at++ ) != 0;
			case 5:
				return version >= 4 && !is_in_list ? ReadWord() : ReadText();
			case 6:
				return Skip( ReadCount( 1 ) );
			case 7:
				return version >= 3 ? ReadInt() : Skip( ID_SIZE );
			case 8:
				at += 4;
				return new Paint( file.Byte( at - 4 ), file.Byte( at - 3 ), file.Byte( at - 2 ), file.Byte( at - 1 ) );
			case 9:
				return Skip( 8 );
			case 10:
			case 12:
				return new Vector( ReadFloat(), ReadFloat(), ReadFloat() );
			case 11:
			case 13:
				return Skip( 16 );
			case 14:
				return Skip( 64 );
			default:
				throw new InvalidDataException( $"unknown kind of value {type}" );
		}
	}

	private DmxElement ReadElement()
	{
		var index = ReadInt();

		// what is in another file is named instead
		if ( index == OUTSIDE )
			ReadText();

		return index < 0 ? null : index < Elements.Count ? Elements[index] : throw new InvalidDataException( "element out of range" );
	}

	private object Skip( int size )
	{
		file.Slice( at, size );
		at += size;
		return null;
	}

	private string ReadWord()
	{
		if ( version < 2 )
			return ReadText();

		var index = version >= 5 ? ReadInt() : ReadShort();
		return index >= 0 && index < words.Length ? words[index] : throw new InvalidDataException( "word out of range" );
	}

	private string ReadText()
	{
		var text = file.Text( at );

		while ( file.Byte( at++ ) != 0 )
		{
		}

		return text;
	}

	private int ReadCount( int item_size )
	{
		at += 4;
		return file.Count( at - 4, item_size );
	}

	private int ReadInt()
	{
		at += 4;
		return file.Int( at - 4 );
	}

	private int ReadShort()
	{
		at += 2;
		return file.UShort( at - 2 );
	}

	private float ReadFloat()
	{
		at += 4;
		return file.Float( at - 4 );
	}
}
