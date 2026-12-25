using System;
using Vector = System.Numerics.Vector3;

// runs the hooks that let scripts change how the player moves
public sealed class MoveHooks : IMoveHooks
{
	private readonly ClientLua lua;
	private LuaRecord record;
	private int last_command;

	public MoveHooks( ClientLua lua )
	{
		this.lua = lua;
	}

	public void Setup( MoveData move, UserCommand command )
	{
		lua.BeginMove( command, move.OldButtons, command.Number <= last_command );
		last_command = Math.Max( last_command, command.Number );
		record = RecordApi.Make( lua, "CMoveData" );
		record.Values["ImpulseCommand"] = command.Impulse;
		Run( "SetupMove", move, RecordApi.Describe( lua, command ) );
	}

	public bool Move( MoveData move )
	{
		Run( "PlayerTick", move );
		return Run( "Move", move );
	}

	public void Jump( float speed )
	{
		lua.RunHook( "OnPlayerJump", lua.LocalPlayer, speed );
	}

	public void Land( float speed, bool is_in_water )
	{
		lua.RunHook( "OnPlayerHitGround", lua.LocalPlayer, is_in_water, false, speed );
	}

	public bool Finish( MoveData move )
	{
		var is_ignored = Run( "FinishMove", move );
		lua.RunHook( "PlayerPostThink", lua.LocalPlayer );
		lua.EndMove();
		return is_ignored;
	}

	// returns false if scripts let the player through something, which they are only asked about what they marked
	public bool ShouldCollide( Entity other )
	{
		var player = lua.LocalPlayer;
		var entity = lua.Entities.Find( other );

		if ( EntityApi.GetNumber( player, EntityStateApi.CHECKED ) == 0 && EntityApi.GetNumber( entity, EntityStateApi.CHECKED ) == 0 )
			return true;

		return lua.RunHook( "ShouldCollide", player, entity ) is { IsNil: true } or { IsTrue: true };
	}

	// runs a hook that can change the movement, returning true if it answers so
	private bool Run( string name, MoveData move, LuaRecord command = null )
	{
		Write( move );
		var answer = command is null ? lua.RunHook( name, lua.LocalPlayer, record ) : lua.RunHook( name, lua.LocalPlayer, record, command );
		Read( move );
		return answer.IsTrue;
	}

	private void Write( MoveData move )
	{
		var values = record.Values;
		values["Buttons"] = (int)move.Buttons;
		values["OldButtons"] = (int)move.OldButtons;
		values["ForwardSpeed"] = move.Forward;
		values["SideSpeed"] = move.Side;
		values["UpSpeed"] = move.Up;
		values["MaxSpeed"] = move.MaxSpeed;
		values["MaxClientSpeed"] = move.MaxClientSpeed;
		values["Angles"] = AngleApi.Make( lua.Api, move.Angles );
		values["MoveAngles"] = AngleApi.Make( lua.Api, move.MoveAngles );
		values["AbsMoveAngles"] = AngleApi.Make( lua.Api, move.MoveAngles );
		values["Origin"] = VectorApi.Make( lua.Api, move.Origin );
		values["Velocity"] = VectorApi.Make( lua.Api, move.Velocity );
	}

	private void Read( MoveData move )
	{
		move.Buttons = (PlayerButtons)(int)record.GetNumber( "Buttons" );
		move.OldButtons = (PlayerButtons)(int)record.GetNumber( "OldButtons" );
		move.Forward = (float)record.GetNumber( "ForwardSpeed" );
		move.Side = (float)record.GetNumber( "SideSpeed" );
		move.Up = (float)record.GetNumber( "UpSpeed" );
		move.MaxSpeed = (float)record.GetNumber( "MaxSpeed" );
		move.MaxClientSpeed = (float)record.GetNumber( "MaxClientSpeed" );
		move.Angles = record.GetVector( "Angles" );
		move.MoveAngles = record.GetVector( "MoveAngles" );
		move.Origin = GetFinite( "Origin", move.Origin );
		move.Velocity = GetFinite( "Velocity", move.Velocity );
	}

	// returns a vector scripts may have changed, or the old one if it is not a place at all
	private Vector GetFinite( string name, Vector old )
	{
		var value = record.GetVector( name );
		return float.IsFinite( value.LengthSquared() ) ? value : old;
	}
}
