using System;
using System.Security.Cryptography;
using System.Text;
using Vector = System.Numerics.Vector3;

// the parts of gmod's util library that only calculate
public static class UtilApi
{
	private const long FIRST_ACCOUNT = 76561197960265728;
	private const int LINE_LENGTH = 72;
	private const int MAX_UNPACKED = 256 * 1024 * 1024;
	private const int NO_SEED = -1;
	private const int LZMA_HEADER = 13;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var last_call = 0.0;

		api.Add( "util.TableToJSON", call => call.Return( Json.Write( call.Table( 1 ), call[2].IsTrue ) ) );
		api.Add( "util.JSONToTable", call => call.Return( Json.Read( api, call.String( 1 ), call[3].IsTrue ) ) );
		api.Add( "util.CRC", call => call.Return( Crc32.Compute( Encoding.Latin1.GetBytes( call.Runtime.ToText( call.Any( 1 ) ) ) ).ToString() ) );
		api.Add( "util.MD5", call => call.Return( Hash( call, MD5.HashData ) ) );
		api.Add( "util.SHA1", call => call.Return( Hash( call, SHA1.HashData ) ) );
		api.Add( "util.SHA256", call => call.Return( Hash( call, SHA256.HashData ) ) );
		api.Add( "util.Base64Encode", EncodeBase64 );
		api.Add( "util.Base64Decode", DecodeBase64 );
		api.Add( "util.Compress", call => call.Return( call.String( 1 ) is { Length: > 0 } text ? Encoding.Latin1.GetString( LzmaEncoder.Compress( Encoding.Latin1.GetBytes( text ) ) ) : "" ) );
		api.Add( "util.Decompress", Decompress );

		api.Add( "util.SteamIDTo64", call => call.Return( ToSteamId64( call.String( 1 ) ).ToString() ) );
		api.Add( "util.SteamIDFrom64", call => call.Return( FormatSteamId( long.TryParse( call.String( 1 ), out var id ) ? id : FIRST_ACCOUNT ) ) );
		api.Add( "util.SharedRandom", call => call.Return( SharedRandom.Get( NO_SEED, call.String( 1 ), call.Integer( 4, 0 ), (float)call.Number( 2 ), (float)call.Number( 3 ) ) ) );
		api.Add( "util.TimerCycle", call =>
		{
			var time = lua.RealTime * 1000;
			(last_call, time) = (time, time - last_call);
			return call.Return( time );
		} );

		api.Add( "util.NetworkIDToString", call => call.Return( lua.Client.GetNetworkString( call.Integer( 1 ) ) is { Length: > 0 } name ? name : LuaValue.Nil ) );
		api.Add( "util.NetworkStringToID", call => call.Return( lua.Client.FindNetworkString( call.String( 1 ) ) ) );
		api.Add( "util.AddNetworkString", call => call.Return( lua.Client.FindNetworkString( call.String( 1 ) ) ) );
		api.Add( "util.PrecacheSound", call => call.Return() );
		api.Add( "util.PrecacheModel", call => call.Return() );

		AddGeometry( api );
	}

	// adds questions about simple shapes
	private static void AddGeometry( LuaApi api )
	{
		api.Add( "util.AimVector", call => call.Return( VectorApi.Make( api, ClientLua.GetAim( call.Angle( 1 ), (float)call.Number( 2 ), (float)call.Number( 3 ), (float)call.Number( 4 ), (float)call.Number( 5 ), (float)call.Number( 6 ) ) ) ) );
		api.Add( "util.IntersectRayWithPlane", call => HitPlane( call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), call.Vector( 4 ) ) is { } point ? call.Return( VectorApi.Make( api, point ) ) : call.Return() );
		api.Add( "util.IntersectRayWithOBB", call => HitBox( api, call ) );
		api.Add( "util.IntersectRayWithSphere", HitSphere );
		api.Add( "util.DistanceToLine", call =>
		{
			var (start, end, point) = (call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ));
			var line = end - start;
			var along = Vector.Dot( point - start, line ) / Math.Max( line.LengthSquared(), float.Epsilon );
			var nearest = start + line * Math.Clamp( along, 0, 1 );
			return call.Return( Vector.Distance( point, nearest ), VectorApi.Make( api, nearest ), along * line.Length() );
		} );
		api.Add( "util.IsBoxIntersectingBox", call => call.Return( IsOrdered( call.Vector( 1 ), call.Vector( 4 ) ) && IsOrdered( call.Vector( 3 ), call.Vector( 2 ) ) ) );
		api.Add( "util.IsBoxIntersectingSphere", call =>
		{
			var nearest = Vector.Clamp( call.Vector( 3 ), call.Vector( 1 ), call.Vector( 2 ) );
			return call.Return( Vector.Distance( nearest, call.Vector( 3 ) ) < call.Number( 4 ) );
		} );
		api.Add( "util.IsSphereIntersectingSphere", call => call.Return( Vector.Distance( call.Vector( 1 ), call.Vector( 3 ) ) <= call.Number( 2 ) + call.Number( 4 ) ) );
		api.Add( "util.IsPointInCone", call =>
		{
			var offset = call.Vector( 1 ) - call.Vector( 2 );
			var along = Vector.Dot( offset, call.Vector( 3 ) );
			return call.Return( along >= 0 && along <= call.Number( 5 ) && Vector.Dot( SourceMath.Normalize( offset ), call.Vector( 3 ) ) >= call.Number( 4 ) );
		} );
	}

	private static string Hash( LuaCall call, Func<byte[], byte[]> hash )
	{
		return Convert.ToHexString( hash( Encoding.Latin1.GetBytes( call.String( 1 ) ) ) ).ToLowerInvariant();
	}

	// gives base64 in short lines, unless the second argument asks for one
	private static int EncodeBase64( LuaCall call )
	{
		var text = Convert.ToBase64String( Encoding.Latin1.GetBytes( call.String( 1 ) ) );

		if ( text.Length == 0 )
			return call.Return( LuaValue.Nil );

		return call.Return( call[2].IsTrue ? text : string.Join( '\n', text.Chunk( LINE_LENGTH ).Select( line => new string( line ) ) ) );
	}

	private static int DecodeBase64( LuaCall call )
	{
		try
		{
			return call.Return( Encoding.Latin1.GetString( Convert.FromBase64String( call.String( 1 ) ) ) );
		}
		catch ( FormatException )
		{
			return call.Return( LuaValue.Nil );
		}
	}

	private static int Decompress( LuaCall call )
	{
		var data = Encoding.Latin1.GetBytes( call.String( 1 ) );
		var limit = Math.Min( call.Number( 2, MAX_UNPACKED ), MAX_UNPACKED );

		if ( data.Length <= LZMA_HEADER || BitConverter.ToUInt64( data, LZMA_HEADER - sizeof( ulong ) ) > limit )
			return call.Return();

		try
		{
			return call.Return( Encoding.Latin1.GetString( Lzma.Decompress( data ) ) );
		}
		catch ( Exception error ) when ( error is System.IO.InvalidDataException or IndexOutOfRangeException )
		{
			return call.Return();
		}
	}

	// returns the 64 bit form of an id like STEAM_0:1:2345, or 0 if it is something else
	private static long ToSteamId64( string id )
	{
		var parts = id.Split( ':' );
		return parts.Length == 3 && parts[0].StartsWith( "STEAM_" ) && long.TryParse( parts[1], out var low ) && long.TryParse( parts[2], out var high ) ? FIRST_ACCOUNT + high * 2 + low : 0;
	}

	// returns the form of an id that players are told
	public static string FormatSteamId( long id )
	{
		var account = Math.Max( id - FIRST_ACCOUNT, 0 );
		return $"STEAM_0:{account & 1}:{account >> 1}";
	}

	private static bool IsOrdered( Vector low, Vector high )
	{
		return low.X <= high.X && low.Y <= high.Y && low.Z <= high.Z;
	}

	// returns where a ray meets a plane, or null if it leads away from it
	private static Vector? HitPlane( Vector start, Vector direction, Vector point, Vector normal )
	{
		var speed = Vector.Dot( direction, normal );
		var distance = Vector.Dot( point - start, normal );

		if ( distance == 0 )
			return start;

		return speed == 0 || distance / speed < 0 ? null : start + direction * (distance / speed);
	}

	// gives where a ray enters a turned box, the side it hit and how far along that is
	private static int HitBox( LuaApi api, LuaCall call )
	{
		var (start, delta, origin, angles) = (call.Vector( 1 ), call.Vector( 2 ), call.Vector( 3 ), call.Angle( 4 ));
		var (low, high) = (call.Vector( 5 ), call.Vector( 6 ));
		var from = SourceMath.Unrotate( start - origin, angles );
		var along = SourceMath.Unrotate( delta, angles );

		if ( Vector.Clamp( from, low, high ) == from )
			return call.Return( VectorApi.Make( api, start ), VectorApi.Make( api, SourceMath.Normalize( delta ) ), 0 );

		var enter = 0f;
		var leave = 1f;
		var normal = Vector.Zero;

		for ( var i = 0; i < 3; i++ )
		{
			if ( along[i] == 0 )
			{
				if ( from[i] < low[i] || from[i] > high[i] )
					return call.Return();

				continue;
			}

			var near = ((along[i] > 0 ? low[i] : high[i]) - from[i]) / along[i];
			var far = ((along[i] > 0 ? high[i] : low[i]) - from[i]) / along[i];

			if ( near > enter )
			{
				enter = near;
				normal = Vector.Zero;
				normal[i] = along[i] > 0 ? -1 : 1;
			}

			leave = Math.Min( leave, far );
		}

		if ( normal == Vector.Zero || enter > leave )
			return call.Return();

		return call.Return( VectorApi.Make( api, start + delta * enter ), VectorApi.Make( api, SourceMath.Rotate( normal, angles ) ), enter );
	}

	// gives how far along a ray enters and leaves a sphere
	private static int HitSphere( LuaCall call )
	{
		var offset = call.Vector( 1 ) - call.Vector( 3 );
		var delta = call.Vector( 2 );
		var radius = (float)call.Number( 4 );
		var a = delta.LengthSquared();
		var b = 2 * Vector.Dot( offset, delta );
		var inside = b * b - 4 * a * (offset.LengthSquared() - radius * radius);

		if ( a == 0 || inside < 0 )
			return call.Return();

		var root = MathF.Sqrt( inside );
		return call.Return( (-b - root) / (2 * a), (-b + root) / (2 * a) );
	}
}
