using System;
using System.Text;
using System.Threading.Tasks;

// what lua asks a web server for
public sealed record WebRequest( string Address, string Method )
{
	public Dictionary<string, string> Headers { get; init; } = new();
	public byte[] Body { get; init; }
	public string BodyType { get; init; } = "";
	public TimeSpan Timeout { get; init; }
}

// what a web server answered, or why it did not
public sealed record WebAnswer( int Code, byte[] Body, IReadOnlyDictionary<string, string> Headers, string Problem = null );

// gmod's function for web requests, which its http library is built on
public static class WebApi
{
	private const int DEFAULT_TIMEOUT = 60;
	private const string FORM = "application/x-www-form-urlencoded";
	private const string TEXT = "text/plain; charset=utf-8";

	private static readonly string[] METHODS = ["GET", "POST", "HEAD", "PUT", "DELETE", "PATCH", "OPTIONS"];

	public static void Add( ClientLua lua )
	{
		lua.Api.Add( "Global.HTTP", call =>
		{
			if ( call[1].Table is not { } data || Read( lua, data ) is not { } request )
				return call.Return( LuaValue.False );

			_ = Send( lua, request, data["success"], data["failed"] );
			return call.Return( LuaValue.True );
		} );
	}

	// returns the request a table describes, or null if it makes no sense
	private static WebRequest Read( ClientLua lua, LuaTable data )
	{
		var method = (data["method"].String?.Text ?? "GET").ToUpperInvariant();

		if ( data["url"].String?.Text is not { Length: > 0 } address || !METHODS.Contains( method ) )
			return null;

		var body = data["body"].String?.Text;
		var type = data["type"].String?.Text ?? TEXT;
		var parameters = string.Join( '&', ReadPairs( lua, data["parameters"].Table ).Select( pair => $"{Escape( pair.Key )}={Escape( pair.Value )}" ) );

		if ( body is null && method == "POST" )
			(body, type) = (parameters, FORM);
		else if ( parameters.Length > 0 && method is "GET" or "HEAD" )
			address += (address.Contains( '?' ) ? "&" : "?") + parameters;

		return new WebRequest( LuaText.FromBytes( address ), method )
		{
			Headers = ReadPairs( lua, data["headers"].Table ),
			Body = body is null ? null : Encoding.Latin1.GetBytes( body ),
			BodyType = type,
			Timeout = TimeSpan.FromSeconds( data["timeout"].TryNumber( out var seconds ) && seconds > 0 ? Math.Min( seconds, DEFAULT_TIMEOUT ) : DEFAULT_TIMEOUT )
		};
	}

	// asks the web server and tells lua what it said on a later frame
	private static async Task Send( ClientLua lua, WebRequest request, LuaValue on_success, LuaValue on_failure )
	{
		var answer = await lua.Fetch( request );

		lua.RunLater( () =>
		{
			if ( answer.Problem is { } problem )
			{
				if ( !on_failure.IsNil )
					lua.Call( on_failure, LuaText.ToBytes( problem ) );

				return;
			}

			var headers = new LuaTable();

			foreach ( var (name, value) in answer.Headers )
			{
				headers[name] = value;
			}

			if ( !on_success.IsNil )
				lua.Call( on_success, answer.Code, Encoding.Latin1.GetString( answer.Body ), headers );
		} );
	}

	private static Dictionary<string, string> ReadPairs( ClientLua lua, LuaTable table )
	{
		var pairs = new Dictionary<string, string>();
		var key = LuaValue.Nil;

		while ( table is not null && table.Next( ref key, out var value ) )
		{
			pairs[lua.Runtime.ToText( key )] = lua.Runtime.ToText( value );
		}

		return pairs;
	}

	private static string Escape( string text )
	{
		return Uri.EscapeDataString( LuaText.FromBytes( text ) );
	}
}
