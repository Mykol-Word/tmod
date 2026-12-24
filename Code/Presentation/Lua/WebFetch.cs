using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

// asks web servers what lua wants to know
public static class WebFetch
{
	private const int MAX_BODY = 64 * 1024 * 1024;

	// returns what the server answers, or why it cannot be reached
	public static async Task<WebAnswer> Send( WebRequest request )
	{
		using var ending = new CancellationTokenSource( request.Timeout );

		try
		{
			using var content = request.Body is null ? null : new ByteArrayContent( request.Body );

			if ( content is not null )
				content.Headers.TryAddWithoutValidation( "Content-Type", request.BodyType );

			var headers = request.Headers.Where( pair => Http.IsHeaderAllowed( pair.Key ) ).ToDictionary( pair => pair.Key, pair => pair.Value );
			using var response = await Http.RequestAsync( request.Address, request.Method, content, headers, ending.Token );
			var body = await response.Content.ReadAsByteArrayAsync( ending.Token );

			if ( body.Length > MAX_BODY )
				return Fail( "the answer is too large" );

			return new WebAnswer( (int)response.StatusCode, body, response.Headers.Concat( response.Content.Headers ).ToDictionary( pair => pair.Key, pair => string.Join( ", ", pair.Value ) ) );
		}
		catch ( Exception error )
		{
			Log.Info( $"web request to {request.Address} failed: {error.Message}" );
			return Fail( "unsuccessful" );
		}
	}

	private static WebAnswer Fail( string problem )
	{
		return new WebAnswer( 0, [], new Dictionary<string, string>(), problem );
	}
}
