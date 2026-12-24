using Vector = System.Numerics.Vector3;

// reads arguments that are gmod's own kinds of value
public static class LuaCallValues
{
	public static Vector Vector( this LuaCall call, int index )
	{
		return call[index].Reference is LuaVector { IsAngle: false } vector ? vector.Value : throw call.Expected( index, "Vector" );
	}

	public static Vector Angle( this LuaCall call, int index )
	{
		return call[index].Reference is LuaVector { IsAngle: true } angle ? angle.Value : throw call.Expected( index, "Angle" );
	}

	public static LuaMatrix Matrix( this LuaCall call, int index )
	{
		return call[index].Reference as LuaMatrix ?? throw call.Expected( index, "VMatrix" );
	}

	public static bool Boolean( this LuaCall call, int index )
	{
		return call[index].IsTrue;
	}

	public static float Float( this LuaCall call, int index, float fallback )
	{
		return (float)call.Number( index, fallback );
	}

	// returns the object of a class a method was called on or given
	public static T Object<T>( this LuaCall call, int index, string type ) where T : LuaUserdata
	{
		return call[index].Reference as T ?? throw call.Expected( index, type );
	}
}
