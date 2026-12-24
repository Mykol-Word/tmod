using System;
using System.Text;

public static class LuaStringLibrary
{
	private const string SPECIAL = "^$*+?.([%-";
	private const int MAX_TEXT = 128 * 1024 * 1024;

	public static void Add( LuaRuntime runtime )
	{
		var library = runtime.AddLibrary( "string",
			("byte", GetBytes),
			("char", MakeText),
			("dump", call => throw new LuaException( "unable to dump given function" )),
			("find", call => Find( call, true )),
			("format", call => call.Return( LuaFormat.Format( call ) )),
			("gmatch", FindEach),
			("gsub", Replace),
			("len", call => call.Return( call.String( 1 ).Length )),
			("lower", call => call.Return( ChangeCase( call.String( 1 ), 'A', 'Z', 32 ) )),
			("match", call => Find( call, false )),
			("rep", Repeat),
			("reverse", Reverse),
			("sub", GetPart),
			("upper", call => call.Return( ChangeCase( call.String( 1 ), 'a', 'z', -32 ) )) );

		library["gfind"] = library["gmatch"];
		runtime.SetMeta( "", new LuaTable { ["__index"] = library } );
	}

	// returns a place in a text, where negative ones count from its end
	private static int FindPlace( int place, int length )
	{
		return place >= 0 ? place : Math.Max( 0, length + place + 1 );
	}

	private static int GetPart( LuaCall call )
	{
		var text = call.String( 1 );
		var first = Math.Max( 1, FindPlace( call.Integer( 2 ), text.Length ) );
		var last = Math.Min( text.Length, FindPlace( call.Integer( 3, -1 ), text.Length ) );
		return call.Return( first > last ? "" : text[(first - 1)..last] );
	}

	private static int GetBytes( LuaCall call )
	{
		var text = call.String( 1 );
		var start = FindPlace( call.Integer( 2, 1 ), text.Length );
		var first = Math.Max( 1, start );
		var last = Math.Min( text.Length, FindPlace( call.Integer( 3, start ), text.Length ) );

		if ( first > last )
			return call.Return();

		if ( last - first >= LuaTableLibrary.MAX_UNPACKED )
			throw new LuaException( "string slice too long" );

		var values = new LuaValue[last - first + 1];

		for ( var i = 0; i < values.Length; i++ )
		{
			values[i] = (double)text[first - 1 + i];
		}

		return call.Return( values );
	}

	private static int MakeText( LuaCall call )
	{
		var letters = new char[call.Count];

		for ( var i = 0; i < letters.Length; i++ )
		{
			var code = call.Integer( i + 1 );
			letters[i] = code is >= 0 and <= byte.MaxValue ? (char)code : throw call.Fail( i + 1, "invalid value" );
		}

		return call.Return( new string( letters ) );
	}

	// changes only plain letters, as every char is a byte
	private static string ChangeCase( string text, char first, char last, int change )
	{
		var letters = text.ToCharArray();

		for ( var i = 0; i < letters.Length; i++ )
		{
			if ( letters[i] >= first && letters[i] <= last )
				letters[i] = (char)(letters[i] + change);
		}

		return new string( letters );
	}

	private static int Repeat( LuaCall call )
	{
		var text = call.String( 1 );
		var count = Math.Max( 0, call.Integer( 2 ) );
		var separator = call.String( 3, "" );

		if ( (long)(text.Length + separator.Length) * count > MAX_TEXT )
			throw new LuaException( "resulting string too large" );

		var result = new StringBuilder( (text.Length + separator.Length) * count );

		for ( var i = 0; i < count; i++ )
		{
			if ( i > 0 )
				result.Append( separator );

			result.Append( text );
		}

		return call.Return( result.ToString() );
	}

	private static int Reverse( LuaCall call )
	{
		var letters = call.String( 1 ).ToCharArray();
		Array.Reverse( letters );
		return call.Return( new string( letters ) );
	}

	// finds a pattern, giving where it is or only what it captured
	private static int Find( LuaCall call, bool is_place_wanted )
	{
		var text = call.String( 1 );
		var pattern = call.String( 2 );
		var start = Math.Clamp( FindPlace( call.Integer( 3, 1 ), text.Length ) - 1, 0, text.Length );

		if ( is_place_wanted && (call[4].IsTrue || pattern.IndexOfAny( SPECIAL.ToCharArray() ) < 0) )
		{
			var place = text.IndexOf( pattern, start, StringComparison.Ordinal );
			return place < 0 ? call.Return( LuaValue.Nil ) : call.Return( place + 1, place + pattern.Length );
		}

		var matcher = new LuaPattern( call.Runtime, text, pattern );
		var is_anchored = pattern.StartsWith( '^' );

		do
		{
			var end = matcher.Match( start, is_anchored ? 1 : 0 );

			if ( end < 0 )
				continue;

			var captures = matcher.GetCaptures( start, end, !is_place_wanted );
			LuaValue[] results = is_place_wanted ? [start + 1, end, .. captures] : captures;
			return call.Return( results );
		}
		while ( ++start <= text.Length && !is_anchored );

		return call.Return( LuaValue.Nil );
	}

	// gives a function that finds the next match each time it is called
	private static int FindEach( LuaCall call )
	{
		var text = call.String( 1 );
		var matcher = new LuaPattern( call.Runtime, text, call.String( 2 ) );
		var start = 0;

		return call.Return( call.Runtime.MakeFunction( "gmatch_aux", next =>
		{
			for ( ; start <= text.Length; start++ )
			{
				var end = matcher.Match( start, 0 );

				if ( end < 0 )
					continue;

				var captures = matcher.GetCaptures( start, end );
				start = end == start ? end + 1 : end;
				return next.Return( captures );
			}

			return next.Return( LuaValue.Nil );
		} ) );
	}

	private static int Replace( LuaCall call )
	{
		var text = call.String( 1 );
		var pattern = call.String( 2 );
		var replacement = call[3];

		if ( !replacement.IsNumber && replacement.Type is not (LuaType.String or LuaType.Table or LuaType.Function) )
			throw call.Expected( 3, "string/function/table" );

		var most = call.Integer( 4, int.MaxValue );
		var is_anchored = pattern.StartsWith( '^' );
		var matcher = new LuaPattern( call.Runtime, text, pattern );
		var result = new StringBuilder();
		var at = 0;
		var count = 0;

		while ( count < most )
		{
			var end = matcher.Match( at, is_anchored ? 1 : 0 );

			if ( end >= 0 )
			{
				count++;
				result.Append( GetReplacement( call, matcher, replacement, text, at, end ) );
			}

			if ( result.Length > MAX_TEXT )
				throw new LuaException( "resulting string too large" );

			if ( end > at )
				at = end;
			else if ( at < text.Length )
				result.Append( text[at++] );
			else
				break;

			if ( is_anchored )
				break;
		}

		if ( at < text.Length )
			result.Append( text, at, text.Length - at );

		return call.Return( result.ToString(), count );
	}

	// returns what a match is replaced with, which is itself if a table or function has nothing for it
	private static string GetReplacement( LuaCall call, LuaPattern matcher, in LuaValue replacement, string text, int start, int end )
	{
		if ( replacement.Table is null && replacement.Function is null )
			return FillIn( matcher, replacement.ToString(), start, end );

		var value = replacement.Function is not null
			? call.Thread.Call( replacement, matcher.GetCaptures( start, end ) )
			: call.Thread.Index( replacement, matcher.GetCapture( 0, start, end ) );

		if ( !value.IsTrue )
			return text[start..end];

		return value.IsNumber || value.String is not null ? value.ToString() : throw new LuaException( $"invalid replacement value (a {value.TypeName})" );
	}

	// returns a replacement text with its %1 and the like filled in
	private static string FillIn( LuaPattern matcher, string replacement, int start, int end )
	{
		if ( !replacement.Contains( '%' ) )
			return replacement;

		var result = new StringBuilder();

		for ( var i = 0; i < replacement.Length; i++ )
		{
			if ( replacement[i] != '%' || ++i == replacement.Length )
				result.Append( i < replacement.Length ? replacement[i] : '\0' );
			else if ( !char.IsAsciiDigit( replacement[i] ) )
				result.Append( replacement[i] );
			else if ( replacement[i] == '0' )
				result.Append( matcher.GetWhole( start, end ) );
			else
				result.Append( matcher.GetCapture( replacement[i] - '1', start, end ).ToString() );
		}

		return result.ToString();
	}
}
