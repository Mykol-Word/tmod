using System;
using Vector = System.Numerics.Vector3;

// the value of one entity property, zero until the server says otherwise
public readonly record struct PropertyValue
{
	public int Int { get; init; }
	public Vector Vector { get; init; }

	// text, an array's elements or a gmod table, depending on the property
	public object Object { get; init; }

	public float Float => Vector.X;
	// a moment in server time, which gmod sends as the two halves of a double
	public double Time => BitConverter.UInt64BitsToDouble( (ulong)BitConverter.SingleToUInt32Bits( Vector.Y ) << 32 | BitConverter.SingleToUInt32Bits( Vector.X ) );
	public string Text => Object as string ?? "";
}
