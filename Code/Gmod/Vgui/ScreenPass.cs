using Vector = System.Numerics.Vector3;

// the ways gmod changes a finished picture of the world
public enum ScreenPassKind
{
	Sharpen,
	Outline,
	Sunbeams,
	Pattern,
	Toytown,
	Bloom,
	Focus,
	Memory
}

// one change of the whole picture, whose sizes and places are shares of the screen
public readonly record struct ScreenPass( ScreenPassKind Kind )
{
	// how much of the change there is
	public float Strength { get; init; }

	// what a pixel needs to be changed
	public float Threshold { get; init; }
	public (float X, float Y) Size { get; init; }
	public (float X, float Y) Place { get; init; }
	public Vector Colour { get; init; }
	public float Saturation { get; init; }

	// how much of this frame is remembered, or 0 for nothing
	public float Remembered { get; init; }
	public LuaTexture Image { get; init; }
}
