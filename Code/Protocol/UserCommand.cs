using System;
using Vector = System.Numerics.Vector3;

// what the player did during one tick
public record struct UserCommand
{
	public const int MAX_KEYS = 5;
	private const int EDICT_BITS = 13;
	private const float POINTING_SCALE = 1000;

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

	// up to five keys and mouse buttons that are held, one in each byte by gmod's numbers
	public ulong Keys { get; set; }
	public bool IsTyping { get; set; }

	// the direction the player points the cursor in to use things without turning, or null
	public Vector? Pointing { get; set; }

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

		if ( WriteChanged( writer, Keys != last.Keys ) )
		{
			// a list with room left ends with a zero
			for ( var i = 0; i < MAX_KEYS; i++ )
			{
				var key = (byte)(Keys >> i * 8);
				writer.WriteByte( key );

				if ( key == 0 )
					break;
			}
		}

		if ( WriteChanged( writer, Wheel != last.Wheel ) )
			writer.WriteByte( (byte)Wheel );

		writer.WriteBit( Pointing is not null );

		if ( WriteChanged( writer, Pointing.GetValueOrDefault() != last.Pointing.GetValueOrDefault() ) )
		{
			var way = Pointing.GetValueOrDefault() * POINTING_SCALE;
			writer.WriteUShort( (ushort)(short)MathF.Round( way.X ) );
			writer.WriteUShort( (ushort)(short)MathF.Round( way.Y ) );
			writer.WriteUShort( (ushort)(short)MathF.Round( way.Z ) );
		}

		writer.WriteBit( IsTyping );

		// motion sensor and forced
		writer.WriteBits( 0, 2 );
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
