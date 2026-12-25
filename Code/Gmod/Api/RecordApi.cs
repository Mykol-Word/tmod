using System;
using Vector = System.Numerics.Vector3;

// an engine object that only holds named values
public class LuaRecord : LuaUserdata
{
	public Dictionary<string, LuaValue> Values { get; } = new();

	public override string Kind => Meta["MetaName"].String.Text;

	public Vector GetVector( string name )
	{
		return Values.GetValueOrDefault( name ).Reference is LuaVector vector ? vector.Value : Vector.Zero;
	}

	public double GetNumber( string name )
	{
		return Values.GetValueOrDefault( name ).Number;
	}
}

// gmod's classes that describe damage, effects and movement
public static class RecordApi
{
	private const int DAMAGE_ID = 15;
	private const int EFFECT_ID = 16;
	private const int MOVE_ID = 17;
	private const int COMMAND_ID = 19;
	private const int BULLET = 2;
	private const int FALL = 32;
	private const int BLAST = 64;
	private const int FULL = 255;

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		api.AddClass( "CTakeDamageInfo", DAMAGE_ID );
		api.AddClass( "CEffectData", EFFECT_ID );
		api.AddClass( "CMoveData", MOVE_ID );
		api.AddClass( "CUserCmd", COMMAND_ID );

		AddFields( lua, "CEffectData", "Angles:Angle Attachment Color DamageType Entity:Entity Flags HitBox Magnitude MaterialIndex Normal:Vector Origin:Vector Radius Scale:1 Start:Vector SurfaceProp" );
		AddFields( lua, "CTakeDamageInfo", "AmmoType:-1 Attacker:Entity BaseDamage Damage DamageBonus DamageCustom DamageForce:Vector DamagePosition:Vector DamageType Inflictor:Entity MaxDamage ReportedPosition:Vector Weapon:Entity" );
		AddFields( lua, "CUserCmd", "Buttons ForwardMove Impulse MouseWheel MouseX MouseY SideMove UpMove ViewAngles:Angle" );
		AddFields( lua, "CMoveData", "AbsMoveAngles:Angle Angles:Angle Buttons ConstraintCenter:Vector ConstraintRadius ConstraintSpeedScale ConstraintWidth FinalIdealVelocity:Vector FinalJumpVelocity:Vector FinalStepHeight ForwardSpeed ImpulseCommand MaxClientSpeed MaxSpeed MoveAngles:Angle OldAngles:Angle OldButtons Origin:Vector SideSpeed UpSpeed Velocity:Vector" );

		api.Add( "Global.EffectData", call => call.Return( Make( lua, "CEffectData" ) ) );
		api.Add( "Global.DamageInfo", call => call.Return( Make( lua, "CTakeDamageInfo" ) ) );

		api.Add( "CTakeDamageInfo:AddDamage", call => ChangeDamage( call, damage => damage + call.Number( 2 ) ) );
		api.Add( "CTakeDamageInfo:SubtractDamage", call => ChangeDamage( call, damage => damage - call.Number( 2 ) ) );
		api.Add( "CTakeDamageInfo:ScaleDamage", call => ChangeDamage( call, damage => damage * call.Number( 2 ) ) );
		api.Add( "CTakeDamageInfo:IsDamageType", call => call.Return( HasFlags( call, "DamageType", call.Integer( 2 ) ) ) );
		api.Add( "CTakeDamageInfo:IsBulletDamage", call => call.Return( HasFlags( call, "DamageType", BULLET ) ) );
		api.Add( "CTakeDamageInfo:IsFallDamage", call => call.Return( HasFlags( call, "DamageType", FALL ) ) );
		api.Add( "CTakeDamageInfo:IsExplosionDamage", call => call.Return( HasFlags( call, "DamageType", BLAST ) ) );

		foreach ( var type in new[] { "CUserCmd", "CMoveData" } )
		{
			api.Add( $"{type}:KeyDown", call => call.Return( HasFlags( call, "Buttons", call.Integer( 2 ) ) ) );
			api.Add( $"{type}:AddKey", call => ChangeButtons( call, buttons => buttons | call.Integer( 2 ) ) );
			api.Add( $"{type}:RemoveKey", call => ChangeButtons( call, buttons => buttons & ~call.Integer( 2 ) ) );
		}

		api.Add( "CMoveData:KeyWasDown", call => call.Return( HasFlags( call, "OldButtons", call.Integer( 2 ) ) ) );
		api.Add( "CMoveData:KeyPressed", call => call.Return( HasFlags( call, "Buttons", call.Integer( 2 ) ) && !HasFlags( call, "OldButtons", call.Integer( 2 ) ) ) );
		api.Add( "CMoveData:KeyReleased", call => call.Return( !HasFlags( call, "Buttons", call.Integer( 2 ) ) && HasFlags( call, "OldButtons", call.Integer( 2 ) ) ) );

		api.Add( "CUserCmd:ClearButtons", call => ChangeButtons( call, _ => 0 ) );
		api.Add( "CUserCmd:ClearMovement", call =>
		{
			foreach ( var name in new[] { "ForwardMove", "SideMove", "UpMove" } )
			{
				Get( call ).Values[name] = 0;
			}

			return call.Return();
		} );
		api.Add( "Global.GetPredictionPlayer", call => call.Return( lua.Predicted is null ? lua.Entities.Null : lua.LocalPlayer ) );
		api.Add( "Player:GetCurrentCommand", call => call.Return( lua.Predicted is { } command && call.Entity( 1 ) == lua.LocalPlayer ? Describe( lua, command ) : LuaValue.Nil ) );
		api.Add( "CUserCmd:CommandNumber", call => call.Return( Get( call ).GetNumber( "Number" ) ) );
		api.Add( "CUserCmd:TickCount", call => call.Return( Get( call ).GetNumber( "Tick" ) ) );
		api.Add( "CUserCmd:IsForced", call => call.Return( LuaValue.False ) );
		api.Add( "CUserCmd:SelectWeapon", call =>
		{
			Get( call ).Values["Weapon"] = call.Entity( 2 );
			return call.Return();
		} );
	}

	// returns an object of one of these classes whose values are all empty
	public static LuaRecord Make( ClientLua lua, string type )
	{
		return new LuaRecord { Meta = lua.Api.GetClass( type ) };
	}

	// returns a command as lua holds it
	public static LuaRecord Describe( ClientLua lua, UserCommand command )
	{
		var record = Make( lua, "CUserCmd" );
		record.Values["Number"] = command.Number;
		record.Values["Tick"] = command.Tick;
		record.Values["Buttons"] = (int)command.Buttons;
		record.Values["ForwardMove"] = command.Forward;
		record.Values["SideMove"] = command.Side;
		record.Values["UpMove"] = command.Up;
		record.Values["Impulse"] = command.Impulse;
		record.Values["MouseWheel"] = command.Wheel;
		record.Values["MouseX"] = command.MouseX;
		record.Values["MouseY"] = command.MouseY;
		record.Values["ViewAngles"] = AngleApi.Make( lua.Api, new Vector( command.Pitch, command.Yaw, 0 ) );
		return record;
	}

	// lets lua turn the player in its own way when the mouse moves, returning null if it leaves that to the game
	public static Vector? ApplyMouse( ClientLua lua, UserCommand command, float x, float y )
	{
		var record = Describe( lua, command );
		var angles = AngleApi.Make( lua.Api, record.GetVector( "ViewAngles" ) );
		return lua.RunHook( "InputMouseApply", record, x, y, angles ).IsTrue ? record.GetVector( "ViewAngles" ) : null;
	}

	// lets lua change a command before it is sent
	public static UserCommand Change( ClientLua lua, UserCommand command )
	{
		var record = Describe( lua, command );
		lua.RunHook( "StartCommand", lua.LocalPlayer, record );
		lua.RunHook( "CreateMove", record );

		var angles = record.GetVector( "ViewAngles" );
		var selected = lua.SelectedWeapon > 0 ? lua.SelectedWeapon : command.Weapon;
		lua.SelectedWeapon = 0;

		return command with
		{
			Buttons = (PlayerButtons)(int)record.GetNumber( "Buttons" ),
			Forward = (float)record.GetNumber( "ForwardMove" ),
			Side = (float)record.GetNumber( "SideMove" ),
			Up = (float)record.GetNumber( "UpMove" ),
			Impulse = (byte)record.GetNumber( "Impulse" ),
			Weapon = record.Values.GetValueOrDefault( "Weapon" ).Reference is LuaEntity { IsValid: true, Index: > 0 } weapon ? weapon.Index : selected,
			Pitch = angles.X,
			Yaw = angles.Y
		};
	}

	// adds a pair of functions for each value, listed with its type or starting number unless that is 0
	public static void AddFields( ClientLua lua, string type, string fields )
	{
		foreach ( var field in fields.Split( ' ' ) )
		{
			var parts = field.Split( ':' );
			var name = parts[0];
			var kind = parts.Length > 1 ? parts[1] : "0";

			lua.Api.Add( $"{type}:Get{name}", call =>
			{
				if ( Get( call ).Values.TryGetValue( name, out var value ) )
					return call.Return( value );

				return call.Return( kind switch
				{
					"Vector" => VectorApi.Make( lua.Api, default ),
					"Angle" => AngleApi.Make( lua.Api, default ),
					"Entity" => lua.Entities.Null,
					"Color" => GlobalApi.MakeColour( lua, (FULL, FULL, FULL, FULL) ),
					"Texture" => default,
					"true" or "false" => kind == "true",
					_ => int.Parse( kind )
				} );
			} );
			lua.Api.Add( $"{type}:Set{name}", call =>
			{
				Get( call ).Values[name] = kind switch
				{
					"Vector" => VectorApi.Make( lua.Api, call.Vector( 2 ) ),
					"Angle" => AngleApi.Make( lua.Api, call.Angle( 2 ) ),
					"Entity" => call[2].IsNil ? lua.Entities.Null : call[2].Reference as LuaEntity ?? throw call.Expected( 2, "Entity" ),
					"Color" => call.Table( 2 ),
					"Texture" => call[2].Reference as LuaTexture ?? lua.Materials.FindTexture( call.String( 2 ) ),
					"true" or "false" => call[2].IsTrue,
					_ => call.Number( 2 )
				};
				return call.Return();
			} );
		}
	}

	private static LuaRecord Get( LuaCall call )
	{
		return call.Object<LuaRecord>( 1, call.Function.Name );
	}

	private static bool HasFlags( LuaCall call, string name, int flags )
	{
		return ((int)Get( call ).GetNumber( name ) & flags) != 0;
	}

	private static int ChangeDamage( LuaCall call, Func<double, double> change )
	{
		Get( call ).Values["Damage"] = change( Get( call ).GetNumber( "Damage" ) );
		return call.Return();
	}

	private static int ChangeButtons( LuaCall call, Func<int, int> change )
	{
		Get( call ).Values["Buttons"] = change( (int)Get( call ).GetNumber( "Buttons" ) );
		return call.Return();
	}
}
