using Vector = System.Numerics.Vector3;

// the value of one entity property, zero until the server says otherwise
public readonly struct PropertyValue
{
	public int Int { get; init; }
	public Vector Vector { get; init; }

	// text, an array's elements or a gmod table, depending on the property
	public object Object { get; init; }

	public float Float => Vector.X;
	public string Text => Object as string ?? "";
}
