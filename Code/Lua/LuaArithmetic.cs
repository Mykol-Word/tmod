using System;

public static class LuaArithmetic
{
	// returns what an arithmetic instruction makes of two numbers
	public static double Calculate( LuaOp op, double a, double b )
	{
		return op switch
		{
			LuaOp.Add => a + b,
			LuaOp.Subtract => a - b,
			LuaOp.Multiply => a * b,
			LuaOp.Divide => a / b,
			LuaOp.Modulo => Modulo( a, b ),
			LuaOp.Power => Math.Pow( a, b ),
			_ => -a
		};
	}

	// returns the remainder with the sign of the divisor
	public static double Modulo( double a, double b )
	{
		return a - Math.Floor( a / b ) * b;
	}

	// returns the event that handles an arithmetic instruction on other values
	public static LuaEvent GetEvent( LuaOp op )
	{
		return op == LuaOp.Negate ? LuaEvent.Unm : op - LuaOp.Add + LuaEvent.Add;
	}
}
