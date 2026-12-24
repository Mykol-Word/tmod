// what the player did during one tick
public record struct UserCommand
{
	private const int EDICT_BITS = 13;

	public int Number { get; set; }
	public int Tick { get; set; }
	public float Pitch { get; set; }
	public float Yaw { get; set; }
	public float Forward { get; set; }
	public float Side { get; set; }
	public float Up { get; set; }
	public PlayerButtons Buttons { get; set; }
	public byte Impulse { get; set; }

	// entity index of the weapon to switch to, or zero
	public int Weapon { get; set; }

	public short MouseX { get; set; }
	public short MouseY { get; set; }
	public sbyte Wheel { get; set; }

	// appends this command as its differences from the one before
	public readonly void Write( BitWriter writer, UserCommand last )
	{
		WriteInt( writer, Number, last.Number + 1 );
		WriteInt( writer, Tick, last.Tick + 1 );
		WriteFloat( writer, Pitch, last.Pitch );
		WriteFloat( writer, Yaw, last.Yaw );
		writer.WriteBit( false );
		WriteFloat( writer, Forward, last.Forward );
		WriteFloat( writer, Side, last.Side );
		WriteFloat( writer, Up, last.Up );
		WriteInt( writer, (int)Buttons, (int)last.Buttons );

		if ( WriteChanged( writer, Impulse != last.Impulse ) )
			writer.WriteByte( Impulse );

		if ( WriteChanged( writer, Weapon != last.Weapon ) )
		{
			writer.WriteBits( (uint)Weapon, EDICT_BITS );
			writer.WriteBit( false );
		}

		if ( WriteChanged( writer, MouseX != last.MouseX ) )
			writer.WriteUShort( (ushort)MouseX );

		if ( WriteChanged( writer, MouseY != last.MouseY ) )
			writer.WriteUShort( (ushort)MouseY );

		// gmod's list of held keys, not sent yet
		writer.WriteBit( false );

		if ( WriteChanged( writer, Wheel != last.Wheel ) )
			writer.WriteByte( (byte)Wheel );

		// world clicking, its direction, typing, motion sensor and forced
		writer.WriteBits( 0, 5 );
	}

	private static void WriteInt( BitWriter writer, int value, int expected )
	{
		if ( WriteChanged( writer, value != expected ) )
			writer.WriteInt( value );
	}

	private static void WriteFloat( BitWriter writer, float value, float expected )
	{
		if ( WriteChanged( writer, value != expected ) )
			writer.WriteFloat( value );
	}

	// appends whether a value follows, and returns the same
	private static bool WriteChanged( BitWriter writer, bool has_changed )
	{
		writer.WriteBit( has_changed );
		return has_changed;
	}
}
