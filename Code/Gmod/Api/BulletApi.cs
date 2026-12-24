using System;
using Vector = System.Numerics.Vector3;

// gmod's bullets, which this side only shows
public static class BulletApi
{
	private const uint MASK_SHOT = 0x46004003;
	private const int DAMAGE_BULLET = 2;
	private const int MAX_BULLETS = 256;
	private const double REACH = 56756;
	private const string TRACER = "Tracer";
	private const string IMPACT = "Impact";

	public static void Add( ClientLua lua )
	{
		var fired = 0;
		lua.Api.Add( "Entity:FireBullets", call =>
		{
			var shooter = call.Entity( 1 );
			var data = call.Table( 2 );
			var copy = Copy( data );
			var answer = lua.RunHook( "EntityFireBullets", shooter, copy );

			if ( !answer.IsNil && !answer.IsTrue )
				return call.Return();

			Fire( lua, shooter, answer.IsTrue ? copy : data, ref fired );
			return call.Return();
		} );
	}

	private static void Fire( ClientLua lua, LuaEntity shooter, LuaTable data, ref int fired )
	{
		var origin = ReadVector( data, "Src" ) ?? lua.GetEyes( shooter ).Position;
		var forward = SourceMath.Normalize( ReadVector( data, "Dir" ) ?? SourceMath.GetAxes( lua.GetEyes( shooter ).Angles ).Forward );
		var spread = ReadVector( data, "Spread" ) ?? Vector.Zero;
		var half = Vector.One * (float)ReadNumber( data, "HullSize", 0 ) / 2;
		var reach = (float)ReadNumber( data, "Distance", REACH );
		var every = (int)ReadNumber( data, "Tracer", 1 );
		var name = data["TracerName"].String?.Text ?? TRACER;
		var ignored = data["IgnoreEntity"].Reference as LuaEntity;
		var (_, left, up) = SourceMath.GetAxes( SourceMath.GetAngles( forward ) );

		for ( var i = 0; i < Math.Clamp( ReadNumber( data, "Num", 1 ), 0, MAX_BULLETS ); i++ )
		{
			var direction = SourceMath.Normalize( forward - left * GetOffset() * spread.X + up * GetOffset() * spread.Y );
			var end = origin + direction * reach;
			var hit = lua.World.Trace( new TraceQuery( origin, end, -half, half, MASK_SHOT, false, entity => entity != shooter.Source && entity != ignored?.Source ) );
			var place = origin + (end - origin) * hit.Fraction;
			var shows_impact = Tell( lua, shooter, data, origin, end, hit );

			if ( every > 0 && fired++ % every == 0 )
				lua.Effects.Play( name, new EffectRequest( name, place ) { Start = origin, Entity = FindWeapon( lua, shooter ), Attachment = 1 } );

			if ( shows_impact && hit.IsHit )
				lua.Effects.Play( IMPACT, new EffectRequest( IMPACT, place ) { Start = origin, Normal = hit.Normal, Entity = lua.Entities.Find( hit.Entity ) } );
		}
	}

	// runs what lua wants done with a bullet that landed, returning false if it is not to be seen
	private static bool Tell( ClientLua lua, LuaEntity shooter, LuaTable data, Vector start, Vector end, in TraceHit hit )
	{
		if ( data["Callback"].IsNil )
			return true;

		var damage = RecordApi.Make( lua, "CTakeDamageInfo" );
		var attacker = data["Attacker"].Reference as LuaEntity ?? shooter;
		var force = ReadNumber( data, "Force", 1 );
		damage.Values["Attacker"] = attacker;
		damage.Values["Inflictor"] = data["Inflictor"].Reference as LuaEntity ?? shooter;
		damage.Values["Damage"] = ReadNumber( data, "Damage", 1 );
		damage.Values["DamageType"] = DAMAGE_BULLET;
		damage.Values["DamagePosition"] = VectorApi.Make( lua.Api, start + (end - start) * hit.Fraction );
		damage.Values["DamageForce"] = VectorApi.Make( lua.Api, SourceMath.Normalize( end - start ) * (float)force );
		var answer = lua.Call( data["Callback"], attacker, TraceApi.Describe( lua, start, end, hit ), damage ).Table?["effects"] ?? default;
		return answer.IsNil || answer.IsTrue;
	}

	private static LuaEntity FindWeapon( ClientLua lua, LuaEntity shooter )
	{
		return EntityApi.GetHandle( lua, shooter, "m_hActiveWeapon" ) is { IsValid: true } weapon ? weapon : shooter;
	}

	// returns a number from -1 to 1 that is most often near 0
	private static float GetOffset()
	{
		return Random.Shared.NextSingle() + Random.Shared.NextSingle() - 1;
	}

	private static Vector? ReadVector( LuaTable data, string key )
	{
		return data[key].Reference is LuaVector vector ? vector.Value : null;
	}

	private static double ReadNumber( LuaTable data, string key, double standard )
	{
		return data[key].TryNumber( out var number ) ? number : standard;
	}

	private static LuaTable Copy( LuaTable table )
	{
		var copy = new LuaTable();
		var key = LuaValue.Nil;

		while ( table.Next( ref key, out var value ) )
		{
			copy.Set( key, value );
		}

		return copy;
	}
}
