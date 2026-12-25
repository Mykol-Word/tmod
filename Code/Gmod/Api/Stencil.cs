// how the number drawing carries has to compare to the one a pixel has, as gmod counts them
public enum StencilTest
{
	Never = 1,
	Less,
	Equal,
	LessEqual,
	Greater,
	NotEqual,
	GreaterEqual,
	Always
}

// what drawing does to a pixel's number, as gmod counts them
public enum StencilAction
{
	Keep = 1,
	Zero,
	Replace,
	IncreaseUpTo,
	DecreaseDownTo,
	Invert,
	Increase,
	Decrease
}

// which pixels drawing reaches by the numbers they have, and what it leaves in them
public readonly record struct Stencil()
{
	private const int FULL = 255;

	public StencilTest Test { get; init; } = StencilTest.Always;
	public StencilAction Fail { get; init; } = StencilAction.Keep;
	public StencilAction Pass { get; init; } = StencilAction.Keep;
	public int Value { get; init; }
	public int TestMask { get; init; } = FULL;
	public int WriteMask { get; init; } = FULL;

	// true if drawing twice at a place could leave something else than drawing once
	public bool DependsOnTurns => Test is not (StencilTest.Never or StencilTest.Always) && (Fail != StencilAction.Keep || Pass != StencilAction.Keep) || IsCounting( Fail ) || IsCounting( Pass );

	// returns true if drawing shows on a pixel with a number
	public bool Shows( int old )
	{
		var (mine, other) = (Value & TestMask, old & TestMask);
		return Test switch
		{
			StencilTest.Never => false,
			StencilTest.Less => mine < other,
			StencilTest.Equal => mine == other,
			StencilTest.LessEqual => mine <= other,
			StencilTest.Greater => mine > other,
			StencilTest.NotEqual => mine != other,
			StencilTest.GreaterEqual => mine >= other,
			_ => true
		};
	}

	// returns the number a pixel has after drawing on it
	public int Change( int old )
	{
		var result = (Shows( old ) ? Pass : Fail) switch
		{
			StencilAction.Zero => 0,
			StencilAction.Replace => Value,
			StencilAction.IncreaseUpTo => int.Min( old + 1, FULL ),
			StencilAction.DecreaseDownTo => int.Max( old - 1, 0 ),
			StencilAction.Invert => ~old,
			StencilAction.Increase => old + 1,
			StencilAction.Decrease => old - 1,
			_ => old
		};
		return (old & ~WriteMask | result & WriteMask) & FULL;
	}

	private static bool IsCounting( StencilAction action )
	{
		return action is not (StencilAction.Keep or StencilAction.Zero or StencilAction.Replace);
	}
}
