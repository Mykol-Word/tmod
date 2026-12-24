using System;
using Vector = System.Numerics.Vector3;

// gmod's angle class, and moving points between the spaces angles and positions make
public static class AngleApi
{
	private const int ID = 11;

	public static void Add( LuaApi api )
	{
		api.AddClass( "Angle", ID );
		VectorApi.AddShared( api, "Angle" );
		var random = new Random();

		api.Add( "Global.Angle", call => call.Return( Make( api, VectorApi.Read( call, "Angle" ) ) ) );
		api.Add( "Global.LerpAngle", call => call.Return( Make( api, SourceMath.Mix( call.Angle( 2 ), call.Angle( 3 ), (float)call.Number( 1 ) ) ) ) );
		api.Add( "Global.LocalToWorld", call => call.Return(
			VectorApi.Make( api, SourceMath.Rotate( call.Vector( 1 ), call.Angle( 4 ) ) + call.Vector( 3 ) ),
			Make( api, SourceMath.Combine( call.Angle( 4 ), call.Angle( 2 ) ) ) ) );
		api.Add( "Global.WorldToLocal", call => call.Return(
			VectorApi.Make( api, SourceMath.Unrotate( call.Vector( 1 ) - call.Vector( 3 ), call.Angle( 4 ) ) ),
			Make( api, SourceMath.Separate( call.Angle( 4 ), call.Angle( 2 ) ) ) ) );

		api.Add( "Angle:__tostring", call => call.Return( VectorApi.Format( call.Angle( 1 ), "0.000" ) ) );
		api.Add( "Angle:__mul", call => call.Return( Make( api, call[1].IsNumber ? call.Angle( 2 ) * (float)call.Number( 1 ) : call.Angle( 1 ) * (float)call.Number( 2 ) ) ) );
		api.Add( "Angle:__div", call => call.Return( Make( api, call.Angle( 1 ) / (float)call.Number( 2 ) ) ) );
		api.Add( "Angle:Forward", call => call.Return( VectorApi.Make( api, SourceMath.GetAxes( call.Angle( 1 ) ).Forward ) ) );
		api.Add( "Angle:Right", call => call.Return( VectorApi.Make( api, -SourceMath.GetAxes( call.Angle( 1 ) ).Left ) ) );
		api.Add( "Angle:Up", call => call.Return( VectorApi.Make( api, SourceMath.GetAxes( call.Angle( 1 ) ).Up ) ) );
		api.Add( "Angle:Normalize", call => VectorApi.Change( call, value => new Vector( SourceMath.Normalize( value.X ), SourceMath.Normalize( value.Y ), SourceMath.Normalize( value.Z ) ) ) );
		api.Add( "Angle:RotateAroundAxis", call => VectorApi.Change( call, value => SourceMath.RotateAroundAxis( value, call.Vector( 2 ), (float)call.Number( 3 ) ) ) );
		api.Add( "Angle:Random", call => VectorApi.Change( call, _ => VectorApi.MakeRandom( call, random, -360, 360 ) ) );
	}

	// returns new angles lua can use
	public static LuaValue Make( LuaApi api, Vector value )
	{
		return new LuaVector { Value = value, IsAngle = true, Meta = api.GetClass( "Angle" ) };
	}
}
